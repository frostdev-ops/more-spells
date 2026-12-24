// SPDX-License-Identifier: MIT
// Tests of the spells' show (src/Show/LookShow.cs, LookKick.cs) on the mod's own looks/show.json. They run offline (tests/Program.cs): the
// show plays into a world that writes down what it is asked for, and the kick onto a recording stage. Only a game shows how it looks.
using System.Numerics;
using System.Text.Json;
using Kiln;
using Kiln.Testing;
using Assert = Kiln.Testing.Assert;

namespace MoreSpells;

internal sealed class RecordingWorld : ILookWorld
{
    internal sealed record Played(long At, string Piece, WorldPosition Where, Quaternion Turn, float Scale, TimeSpan? Life, EntityId On, Slot Slot);

    internal readonly List<Played> Plays = [];
    internal readonly List<(long At, string Spell, WorldPosition Where)> Kicks = [];
    internal readonly Dictionary<EntityId, WorldPosition> Bodies = [];
    internal readonly HashSet<EntityId> Dead = [];
    internal WorldPosition? AimAt;
    internal (WorldPosition From, Vector3 Way)? ViewAt;
    internal double? Floor = 0;
    internal int Busy;
    internal long Now;
    /// <summary>How often the ground was asked for, by the time of the step.</summary>
    internal readonly Dictionary<long, int> Asked = [];

    public WorldPosition? Feet(EntityId who) => Bodies.TryGetValue(who, out var at) ? at : null;
    public bool Here(EntityId caster) => Bodies.ContainsKey(caster) && !Dead.Contains(caster);
    internal readonly HashSet<EntityId> Things = [];
    public bool HasLife(EntityId caster, EntityId struck) => Bodies.ContainsKey(struck) && !Things.Contains(struck);
    public float? Facing(EntityId who) => 0;
    public WorldPosition? Aim(EntityId caster, float range, bool through) => AimAt;
    public (WorldPosition From, Vector3 Way)? View(EntityId caster) => ViewAt;
    internal readonly List<EntityId> Summoned = [];
    public IReadOnlyList<EntityId> Called(EntityId caster, string spell) => Summoned.Where(Bodies.ContainsKey).ToList();

    public bool Ground(WorldPosition from, float down, out WorldPosition? ground)
    {
        ground = null;
        Asked[Now] = Asked.GetValueOrDefault(Now) + 1;
        if (Busy > 0) { Busy--; return false; }
        if (Floor is { } y && from.Y - y >= 0 && from.Y - y <= down) ground = new WorldPosition(from.X, y, from.Z);
        return true;
    }

    public void Play(LookPart part, WorldPosition at, Quaternion turn, float scale, TimeSpan? lifetime) =>
        Plays.Add(new Played(Now, part.Piece, at, turn, scale, lifetime, default, default));
    public void PlayOn(LookPart part, EntityId on, Slot slot, float height, TimeSpan lifetime) =>
        Plays.Add(new Played(Now, part.Piece, default, Quaternion.Identity, 1, lifetime, on, slot));
    public void Kick(LookSpell spell, WorldPosition at) => Kicks.Add((Now, spell.Name, at));

    internal sealed class Held(RecordingWorld world, Played play) : ILookPiece
    {
        internal readonly Played Play = play;
        internal readonly List<WorldPosition> Moves = [];
        internal long? Stopped;
        internal Quaternion Turned = play.Turn;
        public bool Move(WorldPosition at, Quaternion turn)
        {
            if (!world.CanMove) return false;
            Turned = turn;
            Moves.Add(at);
            return true;
        }
        public void Stop() => Stopped ??= world.Now;
    }

    internal readonly List<Held> Holds = [];
    internal bool CanMove = true;
    internal (uint, long)? Action;

    public ILookPiece? Hold(LookPart part, WorldPosition at, Quaternion turn, float scale, TimeSpan lifetime)
    {
        var held = new Held(this, new Played(Now, part.Piece, at, turn, scale, lifetime, default, default));
        Plays.Add(held.Play);
        Holds.Add(held);
        return held;
    }

    public (uint Sequence, long Started)? ActionOf(EntityId who) => Action;
}

internal sealed class LookShowTests
{
    private static readonly EntityId Caster = new(11), Other = new(12), Foe = new(21), Second = new(22), Bolt = new(31), Zone = new(32);

    private static LookSpell Spell(string name)
    {
        var data = LookData.Embedded(out var failure);
        Assert.True(failure == null, failure ?? "");
        return data.Spells[name];
    }

    private static (LookShow Show, RecordingWorld World) Stage()
    {
        var world = new RecordingWorld();
        world.Bodies[Caster] = new WorldPosition(100, 0, 100);
        world.Bodies[Other] = new WorldPosition(104, 0, 100);
        world.Bodies[Foe] = new WorldPosition(110, 0, 100);
        world.Bodies[Second] = new WorldPosition(110, 0, 104);
        return (new LookShow(world), world);
    }

    private static void Run(LookShow show, RecordingWorld world, int ms)
    {
        for (var t = 0; t < ms; t += 10)
        {
            world.Now += 10;
            show.Step(10);
        }
    }

    private static bool Near(WorldPosition a, double x, double y, double z) => a.DistanceTo(new WorldPosition(x, y, z)) < 0.05;

    [KilnTest]
    public void The_cone_lays_its_ground_after_the_breath_ahead_of_where_the_caster_looks()
    {
        var (show, world) = Stage();
        show.Cast(Spell("cone-of-cold"), Caster, Vector3.UnitX);
        Run(show, world, 1000);
        var spikes = world.Plays.Where(p => p.Piece == "ground-spikes").ToList();
        Assert.Equal(3, spikes.Count, "three rows of spikes");
        // the designers tune the rows: where and when each one is comes from the spell's own data. Facing +x, a part's "side" is toward -z.
        var rows = Spell("cone-of-cold").Place.Where(p => p.Piece == "ground-spikes").OrderBy(p => p.At).ToList();
        foreach (var (row, part) in spikes.Zip(rows))
        {
            Assert.True(row.At >= part.At && row.At <= part.At + 20, $"at {part.At} ms, not {row.At}");
            Assert.True(Near(row.Where, 100 + part.Ahead, 0, 100 - part.Side), $"{part.Ahead} m ahead toward +x, on the ground: {row.Where}");
            Assert.True(Vector3.Transform(Vector3.UnitZ, row.Turn).X > 0.99f, "turned with the caster");
        }
        Assert.True(rows[0].Ahead < rows[1].Ahead && rows[1].Ahead < rows[2].Ahead, "one row behind the other");
        var frost = world.Plays.Single(p => p.Piece == "ground-frost");
        var rime = Spell("cone-of-cold").Place.Single(p => p.Piece == "ground-frost");
        Assert.True(frost.At >= rime.At && Near(frost.Where, 100 + rime.Ahead, 0, 100 - rime.Side), "the frost on the ground, ahead, when its time comes");
        Assert.True(world.Plays.All(p => p.Piece is "ground-spikes" or "ground-frost"), "the breath, the cast and the hit are the blocks'");
        Assert.Equal(1, world.Kicks.Count, "one kick, at the cast");
    }

    [KilnTest]
    public void A_caster_who_dies_or_leaves_and_a_world_that_stops_play_nothing_late()
    {
        foreach (var end in new Action<LookShow, RecordingWorld>[]
                 { (_, w) => w.Dead.Add(Caster), (_, w) => w.Bodies.Remove(Caster), (s, _) => s.Clear() })
        {
            var (show, world) = Stage();
            show.Cast(Spell("cone-of-cold"), Caster, Vector3.UnitX);
            Run(show, world, 100);
            var before = world.Plays.Count;
            end(show, world);
            Run(show, world, 2000);
            Assert.Equal(before, world.Plays.Count, "the rows still to come don't come");
        }
    }

    [KilnTest]
    public void A_stream_of_darts_glows_once_in_the_hand_and_scorches_a_spot_once()
    {
        var (show, world) = Stage();
        var darts = Spell("fire-darts");
        for (var i = 0; i < 5; i++)
        {
            show.Cast(darts, Caster, Vector3.UnitX);
            Run(show, world, 200);
        }
        var ember = world.Plays.Where(p => p.Piece == "cast-ember").ToList();
        Assert.Equal(1, ember.Count, "one glow a held stream");
        Assert.True(ember[0].On == Caster && ember[0].Slot == Slot.HandR && ember[0].Life > TimeSpan.Zero, "in the casting hand, with a length");

        for (var i = 0; i < 3; i++)
        {
            show.Impact(darts, LookImpact.Landed, Caster, new EntityId((uint)(40 + i)), EntityId.None, new WorldPosition(115, 1.1, 100));
            Run(show, world, 300);
        }
        var scorch = world.Plays.Where(p => p.Piece == "ground-scorch").ToList();
        Assert.Equal(1, scorch.Count, "one mark where three darts landed");
        Assert.True(Near(scorch[0].Where, 115, 0, 100), "on the ground under the contact");
        show.Impact(darts, LookImpact.Hit, Caster, new EntityId(50), Foe, default);
        Run(show, world, 300);
        Assert.Equal(2, world.Plays.Count(p => p.Piece == "ground-scorch"), "another spot, another mark");
        Assert.Equal(0, world.Kicks.Count, "an everyday spell kicks nothing");
        Run(show, world, 1000);
        show.Cast(darts, Caster, Vector3.UnitX);
        Run(show, world, 100);
        Assert.Equal(2, world.Plays.Count(p => p.Piece == "cast-ember"), "a new stream glows again");
    }

    [KilnTest]
    public void Each_strike_of_the_storm_brings_its_bolt_from_the_sky_its_dust_and_its_kick()
    {
        var (show, world) = Stage();
        var storm = Spell("call-lightning");
        world.AimAt = new WorldPosition(112, 0, 102);
        show.Cast(storm, Caster, Vector3.UnitX);
        Run(show, world, 100);
        Assert.Equal(0, world.Kicks.Count, "no kick as it is cast: the strikes kick");
        world.Plays.Clear();

        show.Impact(storm, LookImpact.Hit, Caster, Zone, Foe, default);
        show.Impact(storm, LookImpact.Hit, Caster, Zone, Second, default);   // the Eternal's fork
        show.Impact(storm, LookImpact.Buff, Caster, Zone, Second, default);  // the stun around it
        Run(show, world, 200);
        var bolts = world.Plays.Where(p => p.Piece == "beam-bolt").ToList();
        Assert.Equal(2, bolts.Count, "a bolt each for the foe and the fork, none for a stun");
        Assert.True(Near(bolts[0].Where, 110, 0, 100) && Math.Abs(bolts[0].Scale - 2.2f) < 0.01f, "22 m of bolt standing on the foe's spot");
        Assert.True(Vector3.Transform(Vector3.UnitZ, bolts[0].Turn).Y > 0.99f, "upright");
        Assert.Equal(2, world.Plays.Count(p => p.Piece == "ground-scorch"), "a mark under each");
        Assert.True(world.Plays.First(p => p.Piece == "wave-dust").At - bolts[0].At >= 50, "the dust follows the bolt");
        Assert.Equal(2, world.Kicks.Count, "a kick each; the player's game takes one");

        Run(show, world, 1500);
        show.Impact(storm, LookImpact.Hit, Caster, Zone, Foe, default);
        Run(show, world, 200);
        Assert.Equal(3, world.Plays.Count(p => p.Piece == "beam-bolt"), "the next tick strikes again");
    }

    [KilnTest]
    public void The_ground_is_asked_again_when_the_game_is_busy()
    {
        var (show, world) = Stage();
        world.Busy = 3;
        show.Cast(Spell("cone-of-cold"), Caster, Vector3.UnitX);
        Run(show, world, 1000);
        Assert.Equal(4, world.Plays.Count, "every mark arrives, some a step late");
    }

    /// <summary>Offline: it reads the pieces from the block files, which a game doesn't have.</summary>
    public void Every_piece_of_the_show_exists_and_what_loops_has_a_length()
    {
        var data = LookData.Embedded(out var failure);
        Assert.True(failure == null, failure ?? "");
        var pieces = Directory.GetFiles("blocks", "kit*.json").SelectMany(f => Vfx(f)).ToHashSet();
        foreach (var spell in data.Spells.Values)
        {
            var all = spell.Cast.Concat(spell.Place).Concat(spell.Trace).Concat(spell.Hit).Concat(spell.Land).Concat(spell.Fly).Concat(spell.Wear)
                .Concat(spell.Worn.Values.SelectMany(v => v));
            foreach (var part in all)
            {
                Assert.True(pieces.Contains("kit-" + part.Piece), $"{spell.Name}: no piece {part.Piece}");
                Assert.True(part.Seconds > 0 || LookShow.Held(part, spell) > TimeSpan.Zero, $"{spell.Name}: {part.Piece} loops without an end");
                Assert.True(part.Tint == null || GameLookWorld.Hex(part.Tint) != null, $"{spell.Name}: {part.Piece} tint {part.Tint}");
            }
            Assert.True(spell.Kick is null or "cast" or "land", spell.Name);
            Assert.True(spell.Kick == null || data.Classes.ContainsKey(spell.Class), $"{spell.Name}: class {spell.Class}");
        }
    }

    private static IEnumerable<string> Vfx(string file)
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(file), new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        return doc.RootElement.TryGetProperty("vfx", out var all) ? [.. all.EnumerateObject().Select(v => v.Name)] : [];
    }

    [KilnTest]
    public void The_kick_follows_the_players_settings_and_never_flashes_more_than_allowed()
    {
        var data = LookData.Embedded(out _);
        var storm = data.Spells["call-lightning"];
        var cls = data.Classes[storm.Class];
        foreach (var (moves, flashes) in new[] { (true, true), (false, true), (true, false) })
        {
            var stage = new RecordingStage(new CameraPose(default, Quaternion.Identity), 58, default) { MovesCamera = moves, Flashes = flashes };
            var kick = new LookKick(stage, () => stage.Now);
            // eight casters' strikes, one every 130 ms
            for (stage.Now = 0; stage.Now < 3000; stage.Now += 130) kick.Play(storm, cls, 1);
            Assert.Equal(moves ? 1 : 0, stage.Shots.Count, "strikes closer than 0.7 s apart kick once");
            Assert.Equal(flashes ? 1 : 0, stage.Screens.Count);
            var later = new LookKick(stage, () => stage.Now);
            for (stage.Now = 10_000; stage.Now < 13_000; stage.Now += 800) later.Play(storm, cls, 1);
            foreach (var shot in stage.Screens) Assert.True(stage.Screens.Count(s => s.At > shot.At - 1000 && s.At <= shot.At) <= FlashGate.Most, "at most three a second");
        }
        var full = LookKick.Shot(cls, 1, 58);
        var half = LookKick.Shot(cls, 0.5f, 58);
        Assert.True(full.Lens!.FieldOfViewDegrees > half.Lens!.FieldOfViewDegrees, "further away, less of it");
        Assert.Equal(0f, cls.Share(cls.Far + 1));
        Assert.Equal(1f, cls.Share(cls.Near));
    }

    [KilnTest]
    public void Pieces_are_turned_as_the_previewer_turns_them()
    {
        Assert.True(Vector3.Transform(Vector3.UnitZ, LookShow.Turn(MathF.PI / 2, 0)).X > 0.999f, "yaw 90 looks along +x");
        Assert.True(Vector3.Transform(Vector3.UnitZ, LookShow.Turn(0, MathF.PI / 2)).Y > 0.999f, "pitch 90 stands a line upright");
        var hand = LookShow.Hand(default, 0);
        Assert.True(Near(hand, 0.38, 1.25, 0.45), $"the caster's hand: {hand}");
    }

    // ------------------------------------------------------------------------------------------------ made-up recipes -----
    // Each new word of a recipe on a small made-up show.json, so these hold whatever the designers change.

    private static readonly LookData Words = LookData.Parse("""
    { "classes": { "event": { "kick": 0.16, "lens": 6, "kickSeconds": 0.6, "tint": 0.3, "tintSeconds": 0.9, "near": 15, "far": 70 } },
      "spells": {
        "meteor-swarm": { "class": "event", "delivery": "self", "kick": "cast",
          "fly": [ { "piece": "orb-sun", "size": 1.6 }, { "piece": "blast-fire", "nth": 2 } ],
          "land": [ { "piece": "blast-fire", "seconds": 1, "low": true }, { "piece": "ground-scorch", "nth": 2, "seconds": 6, "low": true } ] },
        "earthquake": { "class": "event", "delivery": "around", "kick": "cast", "blow": [0, 400, 800] },
        "cloudkill": { "class": "event", "delivery": "zone", "seconds": 6,
          "place": [ { "piece": "volume-gas", "seconds": 2, "moves": { "speed": 1, "ahead": 4 } } ] },
        "wall-of-fire": { "class": "event", "delivery": "zone", "seconds": 2,
          "place": [ { "piece": "volume-flame", "side": -3, "ahead": 5, "seconds": 1 } ] },
        "resurrection": { "class": "event", "delivery": "self", "kick": "cast", "blow": 1900,
          "place": [ { "piece": "sigil", "seconds": 3, "low": true }, { "piece": "wave-light", "at": 1900, "seconds": 1, "low": true } ],
          "hit": [ { "piece": "heal-bloom", "at": 1900, "seconds": 1 } ] },
        "thunder-strike": { "class": "event", "delivery": "self",
          "hit": [ { "piece": "beam-bolt", "pitch": 78, "long": 3.4, "up": -0.9, "seconds": 0.5 } ] },
        "mage-armor": { "class": "event", "worn": { "mage-armor-ward": [ { "piece": "shell-ward", "tint": "#88aaff" } ] } },
        "spirit-guardians": { "class": "event", "keep": [ "spirit-halo" ], "worn": { "spirit-guardians-aura": [ { "piece": "aura-motes" } ] } },
        "haste": { "class": "event", "worn": { "haste-quickened": [ { "piece": "aura-wind" }, { "piece": "aura-motes" } ] } },
        "light": { "class": "event", "worn": { "light-orb": [ { "piece": "orb-sun", "size": 0.2 } ] } },
        "ray-of-frost": { "class": "event", "delivery": "projectile", "trace": [ { "piece": "beam-lattice" } ] },
        "thorn-lash": { "class": "event", "delivery": "projectile" },
        "hold-person": { "class": "event", "delivery": "projectile" },
        "flaming-sphere": { "class": "event", "delivery": "zone", "seconds": 5,
          "land": [ { "piece": "volume-flame", "every": 800, "seconds": 2, "low": true } ] },
        "greater-invisibility": { "class": "event", "delivery": "self", "wear": [ { "piece": "aura-motes", "for": 500 } ] },
        "void-hunger": { "class": "event", "delivery": "zone", "seconds": 6, "kick": "cast", "blow": [0, 4000],
          "place": [ { "piece": "volume-front", "moves": { "speed": 1, "ahead": 4 } }, { "piece": "volume-maw", "at": 120 },
                     { "piece": "hit-shroud", "at": 5000, "seconds": 1 }, { "piece": "hit-grit", "at": 5900, "seconds": 1 } ] },
        "rolling-ball": { "class": "everyday", "delivery": "zone", "seconds": 15,
          "place": [ { "piece": "orb-roll", "up": 0.56, "moves": { "speed": 4, "ahead": 0 } } ] },
        "drain-life": { "class": "event", "delivery": "copy", "trace": [ { "piece": "beam-siphon" } ],
          "land": [ { "piece": "cast-gift", "seconds": 0.5 } ] },
        "web": { "class": "event", "delivery": "zone", "seconds": 12, "hit": [ { "piece": "ground-snare", "seconds": 11.6, "low": true } ] },
        "blade-barrier": { "class": "event", "delivery": "zone", "seconds": 15, "wear": [ { "piece": "ring-swords" } ] },
        "word-of-recall": { "class": "event", "worn": { "word-of-recall-channel": [
          { "piece": "aura-motes", "for": 1600 }, { "piece": "shell-ward", "for": 100, "at": 6000, "every": 9000 } ] } }
      } }
    """);

    [KilnTest]
    public void A_swarm_kicks_and_lands_each_meteor_with_that_blows_own_pieces()
    {
        var (show, world) = Stage();
        var swarm = Words.Spells["meteor-swarm"];
        world.AimAt = new WorldPosition(120, 0, 100);
        show.Cast(swarm, Caster, Vector3.UnitX);
        show.Impact(swarm, LookImpact.Hit, Caster, Zone, Foe, default);   // its own code says where it lands, not the game
        Run(show, world, 500);
        Assert.Equal(0, world.Kicks.Count, "no kick as it is cast");
        Assert.Equal(0, world.Plays.Count);

        show.Landed(swarm, Caster, new WorldPosition(120, 0, 100), 0);
        Run(show, world, 100);
        Assert.Equal(1, world.Plays.Count, "the first meteor: the blast alone");
        show.Landed(swarm, Caster, new WorldPosition(124, 0, 100), 1);
        Run(show, world, 100);
        Assert.Equal(1, world.Plays.Count(p => p.Piece == "ground-scorch"), "the second has its mark too");
        Assert.Equal(2, world.Kicks.Count, "a kick each landing");

        Assert.Equal(1, GreaterEvocation.MeteorHeads(swarm, 0).Length);
        Assert.Equal(2, GreaterEvocation.MeteorHeads(swarm, 1).Length);
        Assert.Equal(1, GreaterEvocation.MeteorHeads(swarm, 2).Length, "after the highest number named, from the first again");
        Assert.Equal(GreaterEvocation.MeteorFall, GreaterEvocation.MeteorHeads(null, 0)[0].Id, "off the list: today's");
    }

    [KilnTest]
    public void A_quake_kicks_at_each_of_its_blows()
    {
        var (show, world) = Stage();
        show.Cast(Words.Spells["earthquake"], Caster, Vector3.UnitX);
        Run(show, world, 1000);
        Assert.Equal(3, world.Kicks.Count);
        Assert.True(world.Kicks[1].At is >= 400 and <= 420 && world.Kicks[2].At is >= 800 and <= 820, "at 0, 400 and 800 ms");
    }

    [KilnTest]
    public void A_cloud_that_travels_is_played_again_where_it_has_got_to_and_a_piece_to_the_side_stands_there()
    {
        var (show, world) = Stage();
        show.Cast(Words.Spells["cloudkill"], Caster, Vector3.UnitX);
        Run(show, world, 8000);
        Assert.Equal(5, world.Plays.Count, "every 1.4 s while the cloud lasts");
        foreach (var play in world.Plays)
            Assert.True(Math.Abs(play.Where.X - (104 + play.At / 1000.0)) < 0.1 && play.Where.Y == 0, $"4 m ahead and 1 m/s on: {play.Where} at {play.At}");

        world.Plays.Clear();
        show.Cast(Words.Spells["wall-of-fire"], Caster, Vector3.UnitX);
        Run(show, world, 100);
        var wall = world.Plays.Single();
        Assert.True(Near(wall.Where, 105, 0, 103), $"5 m ahead and 3 to the left: {wall.Where}");
        Assert.True(Vector3.Transform(Vector3.UnitZ, wall.Turn).X > 0.99f, "not turned by being to a side");
    }

    [KilnTest]
    public void Resurrections_look_is_where_the_ally_gets_up()
    {
        var (show, world) = Stage();
        var spell = Words.Spells["resurrection"];
        show.Cast(spell, Caster, Vector3.UnitX);
        Run(show, world, 2500);
        Assert.Equal(0, world.Plays.Count, "nothing at the caster; a spell that finds nobody shows nothing");
        Assert.Equal(0, world.Kicks.Count);

        world.Now = 0;
        show.Raised(spell, Caster, Foe);
        Run(show, world, 2500);
        Assert.True(world.Plays.All(p => Math.Abs(p.Where.X - 110) < 0.01), "all of it at the ally");
        var bloom = world.Plays.Single(p => p.Piece == "heal-bloom");
        Assert.True(bloom.At >= 1900 && Math.Abs(bloom.Where.Y - LookShow.Body) < 0.01, "on them as they return");
        Assert.Equal(1, world.Kicks.Count);
        Assert.True(world.Kicks[0].At is >= 1900 and <= 1920);
    }

    [KilnTest]
    public void A_blow_struck_with_the_status_on_brings_the_pieces_no_block_can()
    {
        var (show, world) = Stage();
        var spell = Words.Spells["thunder-strike"];
        show.Struck(spell, Caster, Foe);
        show.Struck(spell, Caster, Foe);
        Run(show, world, 100);
        var bolt = world.Plays.Single();
        Assert.True(Near(bolt.Where, 110, 0.15, 100), $"rising from the foe's feet: {bolt.Where}");
        Assert.True(Math.Abs(bolt.Scale - 0.34f) < 0.001f);

        // Armor of Agathys lights up on its wearer, and Shape Earth's crumbs fly from the hand to where it dug
        (show, world) = Stage();
        show.Struck(Spell("armor-of-agathys"), Caster, Caster);
        show.Reached(Spell("shape-earth"), Caster, new WorldPosition(100, 0, 110));
        Run(show, world, 500);
        Assert.True(world.Plays.Count(p => p.Piece == "shell-plates" && p.Where.DistanceTo(new WorldPosition(100, 1, 100)) < 0.1) == 1, "the plates");
        Assert.True(world.Plays.Count(p => p.Piece == "beam-crumbs" && p.Where.DistanceTo(new WorldPosition(100, 1.25, 100)) < 1) == 1, "the crumbs");
    }

    /// <summary>Spiritual Weapon's blade stands upright over the ground ahead of its caster from when its totem is there, as long as that is,
    /// however high or low Kiln has put the totem (it goes with the caster's view). A second one has a blade of its own.</summary>
    [KilnTest]
    public void Spiritual_Weapons_blade_stands_there_as_long_as_its_totem()
    {
        EntityId first = new(501), second = new(502);
        var (show, world) = Stage();
        var spell = Spell("spiritual-weapon");
        show.Cast(spell, Caster, Vector3.UnitX);
        Run(show, world, 600);
        Assert.Equal(0, world.Holds.Count, "nothing is there yet");
        world.Bodies[first] = new WorldPosition(101.4, 0.25, 100);   // the caster looked down
        world.Summoned.Add(first);
        Run(show, world, 50);
        var blade = world.Holds.Single();
        Assert.Equal("spirit-blade", blade.Play.Piece);
        Assert.True(Near(blade.Play.Where, 100 + spell.Ahead, 1.57, 100), $"ahead, its middle 1.57 m up: {blade.Play.Where}");
        Assert.Equal(TimeSpan.FromSeconds(30), blade.Play.Life);
        Run(show, world, 5000);
        show.Cast(spell, Caster, Vector3.UnitX);
        world.Bodies[second] = new WorldPosition(102, 1.57, 100);
        world.Summoned.Add(second);
        Run(show, world, 500);
        Assert.Equal(2, world.Holds.Count, "one for each");
        Assert.True(blade.Stopped == null, "the first one still stands");
        world.Bodies.Remove(first);
        Run(show, world, 50);
        Assert.True(blade.Stopped != null && world.Holds[1].Stopped == null, "gone with its own totem");
        // a cast that calls nothing (its totem was refused) has no blade, not an old one's whose time is up, and is not waited for
        Run(show, world, 31000);
        var before = world.Holds.Count;
        show.Cast(spell, Caster, Vector3.UnitX);
        Run(show, world, LookShow.CalledMs + 1000);
        world.Bodies[first] = new WorldPosition(102, 1.57, 100);
        Run(show, world, 1000);
        Assert.Equal(before, world.Holds.Count);
    }

    /// <summary>The ground a show lays for a zone reaches the edge where the zone hurts, and not much past it. Offline:
    /// <paramref name="kit"/> and <paramref name="spells"/> are the block files with the piece and the spell.</summary>
    internal static void The_ground_of_a_zone_reaches_as_far_as_it_hurts(string name, string piece, string kit, string spells)
    {
        var options = new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };
        using var pieces = JsonDocument.Parse(kit, options);
        using var blocks = JsonDocument.Parse(spells, options);
        var radius = blocks.RootElement.GetProperty("spells").GetProperty(name).GetProperty("delivery").GetProperty("radius").GetSingle();
        var part = Spell(name).Place.First(p => p.Piece == piece);
        var widest = pieces.RootElement.GetProperty("vfx").GetProperty("kit-" + piece).GetProperty("particles").EnumerateArray()
            .Where(p => p.TryGetProperty("mesh", out var mesh) && mesh.GetString() == "quad-xz").Select(p => p.GetProperty("size"))
            .Max(s => s.ValueKind == JsonValueKind.Array ? s.EnumerateArray().Max(v => v.GetSingle()) : s.GetSingle());
        Assert.InRange(widest * (part.Size ?? 1) / 2, radius * 0.95f, radius * 1.25f, $"{name}: {piece} against its {radius} m");
    }

    [KilnTest]
    public void A_bolt_that_is_there_at_once_has_its_line_at_the_cast_whatever_it_strikes()
    {
        foreach (var (name, reach) in new[] { ("lightning-bolt", 30f), ("thorn-lash", 20f), ("scorching-ray", 32f), ("disintegrate", 50f) })
        {
            var spell = Spell(name);
            var piece = spell.Trace[0].Piece;
            Assert.True(spell.Delivery == "projectile" && spell.Trace.All(t => t.Piece == piece), $"{name}: a bolt with one kind of line");
            float Long(RecordingWorld world) => world.Plays.First(p => p.Piece == piece).Scale * 10;
            // into the air: the game names the ground far below the view's end
            var (show, world) = Stage();
            world.AimAt = new WorldPosition(100 + reach, -40, 100);
            show.Cast(spell, Caster, Vector3.UnitX);
            Run(show, world, 1000);
            Assert.Equal(spell.Trace.Count, world.Plays.Count(p => p.Piece == piece), $"{name} into the air: its line, once");
            Assert.InRange(world.Plays.First(p => p.Piece == piece).At, 10L, 20L, $"{name}: at the cast");
            Assert.InRange(Long(world), reach - 0.6f, reach + 0.1f, $"{name}: as far as it reaches");
            // at two foes, a wall behind them
            (show, world) = Stage();
            world.AimAt = new WorldPosition(112, 1.2, 100);
            show.Cast(spell, Caster, Vector3.UnitX);
            foreach (var foe in new[] { Foe, Second }) show.Impact(spell, LookImpact.Hit, Caster, Bolt, foe, default);
            show.Impact(spell, LookImpact.Landed, Caster, Bolt, EntityId.None, new WorldPosition(112, 1.2, 100));
            Run(show, world, 1000);
            var hits = spell.Hit.Count(h => h.Piece == piece);
            Assert.Equal(spell.Trace.Count + 2 * hits, world.Plays.Count(p => p.Piece == piece), $"{name} at two foes: its line once");
            Assert.InRange(Long(world), 11f, 12.1f, $"{name}: to the wall");
            Assert.Equal(2 * spell.Hit.Count, world.Plays.Count(p => p.Where.X > 108 && spell.Hit.Any(h => h.Piece == p.Piece)), $"{name}: and two hits");
        }
        // Scorching Ray's perk: five rays, five lines, each its own way, the fan as even as the recipe's three
        var rays = Spell("scorching-ray");
        var (fan, sky) = Stage();
        fan.Cast(rays, Caster, Vector3.UnitX, 5);
        Run(fan, sky, 1000);
        var ways = sky.Plays.Where(p => p.Piece == rays.Trace[0].Piece).Select(p => Vector3.Transform(Vector3.UnitZ, p.Turn))
            .Select(way => MathF.Atan2(way.X, way.Z)).Order().ToList();
        Assert.Equal(5, ways.Count, "a line for each ray");
        for (var i = 1; i < 5; i++) Assert.InRange(ways[i] - ways[i - 1], (ways[4] - ways[0]) / 4 - 0.001f, (ways[4] - ways[0]) / 4 + 0.001f, $"line {i}: evenly apart");
        Assert.True(ways[4] - ways[0] > 0.01f, "a fan");
        Assert.Equal(2, LookShow.Rays(Spell("lightning-bolt"), 3).Count(), "one bolt drawn with two lines stays that");
        // Ray of Frost's comes as it strikes, without a wait
        var (frost, there) = Stage();
        frost.Impact(Spell("ray-of-frost"), LookImpact.Hit, Caster, Bolt, Foe, default);
        frost.Impact(Spell("ray-of-frost"), LookImpact.Landed, Caster, Bolt, EntityId.None, new WorldPosition(110, 1, 100));
        Run(frost, there, 500);
        var line = there.Plays.Where(p => p.Piece == "beam-lattice" && p.Where.X < 102).ToList();
        Assert.True(line.Count == 1 && line[0].At <= 20, "one line, at once");
    }

    [KilnTest]
    public void The_show_leaves_questions_about_the_ground_to_the_spells()
    {
        var (show, world) = Stage();
        var spell = Spell("earthquake");
        var part = spell.Place.First(p => p.Low);
        show.Zone(spell with { Place = [.. Enumerable.Range(0, 70).Select(i => part with { At = 0, Every = 0, Piece = "blast-dust", Ahead = i })] }, Caster, Zone,
            new WorldPosition(100, 0, 120));
        Run(show, world, 200);
        Assert.True(world.Asked.Values.Max() <= LookShow.AsksAStep, $"{world.Asked.Values.Max()} in one step");
        Assert.Equal(70, world.Plays.Count(p => p.Piece == "blast-dust"), "and every piece still comes");
    }

    [KilnTest]
    public void What_a_beam_does_only_after_a_while_comes_once_and_not_after_it_is_let_go()
    {
        var (show, world) = Stage();
        void Strike(int times)
        {
            for (var i = 0; i < times; i++)
            {
                show.Impact(Spell("ice-beam"), LookImpact.Hit, Caster, Bolt, Foe, default);
                Run(show, world, 250);
            }
        }
        Strike(4);
        var let = world.Now;
        Run(show, world, 5000);
        Assert.Equal(0, world.Plays.Count(p => p.Piece == "blast-frost"), "a second of cold freezes nobody");
        Assert.True(world.Plays.All(p => p.At <= let + 600), "and nothing more comes once it is let go");
        var from = world.Now;
        Strike(16);
        Run(show, world, 5000);
        var burst = world.Plays.Single(p => p.Piece == "blast-frost");
        Assert.InRange(burst.At - from, 3000L, 3030L, "as the foe freezes");
    }

    [KilnTest]
    public void The_rolling_balls_fire_is_dropped_along_its_way_from_the_first_foe_it_touches()
    {
        var (show, world) = Stage();
        var ball = Words.Spells["flaming-sphere"];
        world.AimAt = new WorldPosition(108, 0, 100);
        world.Bodies[Zone] = new WorldPosition(110, 0, 100);
        show.Cast(ball, Caster, Vector3.UnitX);
        Run(show, world, 1000);
        Assert.Equal(0, world.Plays.Count, "where it is, the game says only as it strikes");
        for (var tick = 0; tick < 4; tick++)   // it burns two foes, four times a second
        {
            show.Impact(ball, LookImpact.Hit, Caster, Zone, Foe, default);
            show.Impact(ball, LookImpact.Hit, Caster, Zone, Second, default);
            Run(show, world, 250);
        }
        Assert.Equal(2, world.Plays.Count, "a patch every 0.8 s, however many it burns");
        world.Bodies[Zone] = new WorldPosition(114, 0, 101);
        Run(show, world, 900);
        Assert.True(Near(world.Plays[^1].Where, 114, 0, 101), $"where the ball has rolled to: {world.Plays[^1].Where}");
        Run(show, world, 5000);
        var count = world.Plays.Count;
        Assert.True(world.Plays.All(p => p.At < 5100), "none after its 5 seconds");
        Run(show, world, 3000);
        Assert.Equal(count, world.Plays.Count);
    }

    [KilnTest]
    public void A_zone_that_says_where_it_is_places_its_pieces_there_and_then()
    {
        var (show, world) = Stage();
        show.Signalled = spell => spell.Delivery == "zone";
        world.AimAt = new WorldPosition(108, 0, 100);
        var ball = Words.Spells["flaming-sphere"];
        world.Bodies[Zone] = new WorldPosition(112, 0, 100);
        show.Cast(Words.Spells["cloudkill"], Caster, Vector3.UnitX);
        Run(show, world, 800);
        Assert.Equal(0, world.Plays.Count, "nothing until the zone is there");
        show.Zone(Words.Spells["cloudkill"], Caster, Zone, new WorldPosition(104, 0, 100));
        Run(show, world, 100);
        Assert.True(Near(world.Plays.Single().Where, 104, 0, 100), "where the zone appeared, not ahead of it again");

        var (trail, there) = Stage();
        trail.Signalled = spell => spell.Delivery == "zone";
        there.Bodies[Zone] = new WorldPosition(112, 0, 100);
        trail.Cast(ball, Caster, Vector3.UnitX);
        trail.Zone(ball, Caster, Zone, new WorldPosition(112, 0, 100));
        Run(trail, there, 900);
        Assert.Equal(2, there.Plays.Count, "the ball's fire from the start, foes or none");
        trail.Impact(ball, LookImpact.Hit, Caster, Zone, Foe, default);
        Run(trail, there, 100);
        Assert.Equal(2, there.Plays.Count, "one trail, not a second from its first hit");
    }

    [KilnTest]
    public void A_zones_looping_pieces_go_with_it_and_end_with_it()
    {
        var (show, world) = Stage();
        show.Signalled = spell => spell.Delivery == "zone";
        var spell = Words.Spells["void-hunger"];
        world.Bodies[Zone] = new WorldPosition(104, 0, 100);
        show.Cast(spell, Caster, Vector3.UnitX);
        show.Zone(spell, Caster, Zone, new WorldPosition(104, 0, 100));
        Run(show, world, 300);
        Assert.Equal(2, world.Holds.Count, "the front and the hole are held");
        Assert.True(world.Holds.All(h => Near(h.Play.Where, 104, 0, 100) && h.Play.Life <= TimeSpan.FromSeconds(6)), "at the zone, for no longer than it");
        world.Bodies[Zone] = new WorldPosition(105, 0, 100);
        Run(show, world, 1000);
        Assert.True(world.Holds.All(h => Near(h.Moves[^1], 105, 0, 100)), "they go where the zone goes");
        Assert.Equal(1, world.Holds.Single(h => h.Play.Piece == "volume-maw").Moves.Count, "what has no speed of its own is told once a move");
        Assert.True(world.Holds.Single(h => h.Play.Piece == "volume-front").Moves.Count > 10, "what travels goes there at the zone's speed");
        world.Bodies.Remove(Zone);
        Run(show, world, 6000);
        Assert.True(world.Holds.All(h => h.Stopped != null) && show.Holding == 0, "stopped with the zone");
        Assert.True(world.Plays.Count == 2 && world.Kicks.Count == 1, "a zone that ended early has no collapse and no second blow");

        var (full, there) = Stage();
        full.Signalled = spell => spell.Delivery == "zone";
        there.Bodies[Zone] = new WorldPosition(104, 0, 100);
        full.Cast(spell, Caster, Vector3.UnitX);
        full.Zone(spell, Caster, Zone, new WorldPosition(104, 0, 100));
        Run(full, there, 5870);
        there.Bodies.Remove(Zone);
        Run(full, there, 200);
        Assert.True(there.Plays.Any(p => p.Piece == "hit-shroud") && there.Plays.Any(p => p.Piece == "hit-grit"), "its closing piece still plays");
        Assert.Equal(2, there.Kicks.Count, "both blows");

        var (stopped, gone) = Stage();
        stopped.Signalled = spell => spell.Delivery == "zone";
        gone.Bodies[Zone] = new WorldPosition(104, 0, 100);
        stopped.Zone(spell, Caster, Zone, new WorldPosition(104, 0, 100));
        Run(stopped, gone, 300);
        stopped.Clear();
        Assert.True(gone.Holds.Count == 2 && gone.Holds.All(h => h.Stopped != null) && stopped.Holding == 0, "a world that stops takes them down");
    }

    [KilnTest]
    public void A_late_blow_is_left_out_when_the_caster_fell_also_if_they_are_back()
    {
        var (show, world) = Stage();
        show.Signalled = spell => spell.Delivery == "zone";
        var spell = Words.Spells["void-hunger"];
        world.Bodies[Zone] = new WorldPosition(104, 0, 100);
        show.Zone(spell, Caster, Zone, new WorldPosition(104, 0, 100));
        Run(show, world, 300);
        world.Dead.Add(Caster);
        show.Gone(Caster);
        world.Dead.Remove(Caster);
        Run(show, world, 6000);
        Assert.Equal(1, world.Kicks.Count, "the blow at 4 s is not made up for");
        Assert.True(!world.Plays.Any(p => p.Piece is "hit-shroud" or "hit-grit"), "nor anything else that was still to come");
        show.Zone(spell, Caster, Zone, new WorldPosition(104, 0, 100));
        Run(show, world, 6000);
        Assert.Equal(3, world.Kicks.Count, "their next cast is whole");
    }

    [KilnTest]
    public void What_a_moving_zone_carries_rolls_with_it_and_never_drifts_off()
    {
        var (show, world) = Stage();
        show.Signalled = spell => spell.Delivery == "zone";
        var zone = new WorldPosition(100, 0, 100);
        world.Bodies[Zone] = zone;
        show.Zone(Words.Spells["rolling-ball"], Caster, Zone, zone);
        Run(show, world, 20);
        var ball = world.Holds.Single();
        WorldPosition Ball() => ball.Moves.Count > 0 ? ball.Moves[^1] : ball.Play.Where;
        var before = Ball();
        double worst = 0, hop = 0;
        // the zone as the game moves it: a metre a step, now and then early, along x, then along z, then it stands at its foe
        for (int ms = 10, next = 250, steps = 0; ms <= 5000; ms += 10)
        {
            if (ms >= next && steps < 14)
            {
                zone = ++steps <= 8 ? new WorldPosition(zone.X + 1, 0, zone.Z) : new WorldPosition(zone.X, 0, zone.Z + 1);
                next += steps % 3 == 0 ? 230 : 250;
            }
            world.Bodies[Zone] = zone;
            Run(show, world, 10);
            hop = Math.Max(hop, Ball().DistanceTo(before));
            before = Ball();
            worst = Math.Max(worst, new WorldPosition(before.X, 0, before.Z).DistanceTo(zone));
            if (ms == 1500) Assert.True(Vector3.Dot(Vector3.Transform(Vector3.UnitZ, ball.Turned), Vector3.UnitX) > 0.99f, "it is turned the way it rolls");
        }
        Assert.True(worst <= 1.15, $"at most a step behind: {worst}");
        Assert.True(hop <= 0.05, $"it rolls, it does not hop: {hop}");
        Assert.True(Near(Ball(), zone.X, 0.56, zone.Z), $"and ends where the zone stands: {Ball()}");
        Assert.True(world.Holds.Count == 1, "one showing for the whole way");
        world.Bodies.Remove(Zone);
        Run(show, world, 20);
        Assert.True(ball.Stopped != null && show.Holding == 0, "gone with the zone");

        var (stuck, there) = Stage();
        stuck.Signalled = spell => spell.Delivery == "zone";
        there.CanMove = false;
        there.Bodies[Zone] = new WorldPosition(100, 0, 100);
        stuck.Zone(Words.Spells["rolling-ball"], Caster, Zone, new WorldPosition(100, 0, 100));
        Run(stuck, there, 20);
        there.Bodies[Zone] = new WorldPosition(101, 0, 100);
        Run(stuck, there, 600);
        Assert.True(there.Holds.Count >= 2 && there.Holds[^1].Play.Where.X > 100.5 && there.Holds.Take(there.Holds.Count - 1).All(h => h.Stopped != null),
            "where an effect cannot be moved it is played again where the zone is, one at a time");
    }

    [KilnTest]
    public void What_a_held_beam_draws_back_arrives_in_the_hand()
    {
        var (show, world) = Stage();
        world.Action = (7, 1000);
        for (var i = 0; i < 8; i++)
        {
            show.Impact(Words.Spells["drain-life"], LookImpact.Hit, Caster, Bolt, Foe, default);
            Run(show, world, 250);
        }
        var gifts = world.Plays.Where(p => p.Piece == "cast-gift").ToList();
        Assert.Equal(3, gifts.Count, "one every 0.6 s of the 2 s it is held");
        Assert.True(gifts.All(g => g.Where.DistanceTo(new WorldPosition(100, 1.25, 100)) < 1), "in the hand, not on the foe");
        world.Action = (9, 5000);
        Run(show, world, 2000);
        Assert.Equal(3, world.Plays.Count(p => p.Piece == "cast-gift"), "none once it is let go");
    }

    [KilnTest]
    public void A_held_beam_draws_nothing_out_of_furniture()
    {
        var (show, world) = Stage();
        world.Action = (7, 1000);
        world.Things.Add(Foe);
        for (var i = 0; i < 8; i++)
        {
            show.Impact(Words.Spells["drain-life"], LookImpact.Hit, Caster, Bolt, Foe, default);
            Run(show, world, 250);
        }
        Assert.Equal(0, world.Plays.Count(p => p.Piece == "cast-gift"), "a bookshelf has nothing to give");
        Assert.True(world.Plays.Any(p => p.Piece == "beam-siphon"), "the beam itself still shows");
        world.Things.Clear();   // and on to a creature with the same beam
        for (var i = 0; i < 8; i++)
        {
            show.Impact(Words.Spells["drain-life"], LookImpact.Hit, Caster, Bolt, Foe, default);
            Run(show, world, 250);
        }
        Assert.Equal(3, world.Plays.Count(p => p.Piece == "cast-gift"), "from a creature it arrives as before");
    }

    [KilnTest]
    public void A_long_piece_on_a_foe_is_not_piled_up_by_a_ticking_zone()
    {
        var (show, world) = Stage();
        for (var i = 0; i < 24; i++)
        {
            show.Impact(Words.Spells["web"], LookImpact.Hit, Caster, Bolt, Foe, default);
            Run(show, world, 500);
        }
        Assert.Equal(2, world.Plays.Count(p => p.Piece == "ground-snare"), "once, and again when the first is over");

        // a status reports no place of its own: once whom it was put on is gone, there is nowhere to show it
        world.Plays.Clear();
        show.Impact(Words.Spells["web"], LookImpact.Buff, Caster, Bolt, new EntityId(999), default);
        Run(show, world, 500);
        Assert.Equal(0, world.Plays.Count, "not at the world's origin");
    }

    [KilnTest]
    public void Pieces_on_struck_foes_have_a_ceiling_and_room_again_after()
    {
        var (show, world) = Stage();
        var spell = Words.Spells["resurrection"] with { Name = "crowd", Delivery = "around", Land = [] };
        var next = 1000;
        void Strike(int foes)
        {
            for (var i = 0; i < foes; i++)
            {
                var foe = new EntityId((uint)next++);
                world.Bodies[foe] = new WorldPosition(105, 0, 100 + i * 0.1);
                show.Impact(spell, LookImpact.Hit, Caster, Bolt, foe, default);
            }
            Run(show, world, 2500);
        }
        Strike(150);
        Assert.Equal(LookShow.MostOnFoes, world.Plays.Count, "no more pieces on foes than the ceiling");
        Run(show, world, 1000);
        Strike(10);
        Assert.Equal(LookShow.MostOnFoes + 10, world.Plays.Count, "and room again once those are over");
    }

    [KilnTest]
    public void A_held_beam_has_one_line_that_follows_until_it_is_let_go()
    {
        var (show, world) = Stage();
        var spell = Words.Spells["drain-life"];
        world.Action = (7, 1000);
        void Strike(int times)
        {
            for (var i = 0; i < times; i++)
            {
                show.Impact(spell, LookImpact.Hit, Caster, Bolt, Foe, default);
                Run(show, world, 250);
            }
        }
        Strike(8);
        var line = world.Holds.Single();
        Assert.True(Math.Abs(line.Play.Scale - 0.956f) < 0.01f && line.Moves.Count == 0, "from the hand to the foe, and still");
        world.Bodies[Foe] = new WorldPosition(110, 0, 100.3);
        Run(show, world, 20);
        Assert.True(world.Holds.Count == 1 && line.Moves.Count == 1, "it turns after the foe");
        world.Bodies[Foe] = new WorldPosition(105, 0, 100);
        Run(show, world, 20);
        Assert.True(world.Holds.Count == 2 && line.Stopped != null && world.Holds[1].Play.Scale < 0.5f, "much shorter: played anew at its length");
        world.Action = (9, 5000);
        Run(show, world, 20);
        Assert.True(world.Holds[1].Stopped != null && show.Holding == 0, "let go");
        Strike(2);
        Assert.Equal(3, world.Holds.Count, "taken up again");
        Run(show, world, LookShow.BeamSilenceMs);
        Assert.True(world.Holds[2].Stopped != null && show.Holding == 0, "nothing struck for a while");
        Strike(1);
        world.Dead.Add(Caster);
        Run(show, world, 20);
        Assert.True(world.Holds.Count == 4 && show.Holding == 0, "and with its caster");
        world.Dead.Clear();
        show.Impact(spell, LookImpact.Hit, Caster, Bolt, Foe, default);
        show.Gone(Caster);   // fell before the line began
        Run(show, world, 2000);
        Assert.Equal(4, world.Holds.Count, "no line of a caster who fell");
        Strike(1);
        Assert.Equal(5, world.Holds.Count, "and their next beam has its line");
    }

    [KilnTest]
    public void A_held_beam_is_seen_also_where_it_meets_nobody()
    {
        foreach (var (name, line) in new[] { ("ice-beam", "beam-hold"), ("drain-life", "beam-siphon") })
        {
            var (show, world) = Stage();
            var spell = Spell(name);
            Assert.True(LookShow.Channelled(spell), $"{name} is held");
            world.Action = (7, 1000);
            // into the air: the game names the ground far below the view's end
            world.ViewAt = (new WorldPosition(100, 1.6, 100), Vector3.UnitX);
            world.AimAt = new WorldPosition(120, -40, 100);
            show.Cast(spell, Caster, Vector3.UnitX);
            Run(show, world, 3000);
            var beam = world.Holds.Single();
            Assert.True(beam.Play.Piece == line && beam.Play.At <= 20 && beam.Stopped == null, $"{name}: its line from the cast on, for as long as it is held");
            Assert.InRange(beam.Play.Scale * 10, 19.3f, 20f, $"{name}: as far as it reaches");
            Assert.True(world.Plays.All(p => p.Piece != "cast-gift"), $"{name}: nobody gives it anything");
            var again = spell.Trace.Where(t => t.Every > 0).Sum(t => (3000 - t.At) / t.Every + 1);
            Assert.InRange(world.Plays.Count(p => spell.Trace.Any(t => t.Every > 0 && t.Piece == p.Piece)), again - 1, again, $"{name}: what comes again on it");
            // it turns with the view, and ends at a wall
            world.ViewAt = (new WorldPosition(100, 1.6, 100), Vector3.UnitZ);
            Run(show, world, 20);
            Assert.True(world.Holds.Count == 1 && Vector3.Transform(Vector3.UnitZ, beam.Turned).Z > 0.99f, $"{name}: it follows the view");
            world.AimAt = new WorldPosition(100, 1.6, 108);
            Run(show, world, 400);
            Assert.True(world.Holds.Count == 2 && beam.Stopped != null, $"{name}: played anew, shorter");
            Assert.InRange(world.Holds[1].Play.Scale * 10, 7f, 8f, $"{name}: to the wall");
            // on a foe it goes to them, and off them again soon after
            show.Impact(spell, LookImpact.Hit, Caster, Bolt, Foe, default);
            Run(show, world, 300);
            Assert.True(Vector3.Transform(Vector3.UnitZ, world.Holds[^1].Turned).X > 0.99f, $"{name}: at the foe it strikes");
            Run(show, world, 1000);
            Assert.True(Vector3.Transform(Vector3.UnitZ, world.Holds[^1].Turned).Z > 0.99f && show.Holding == 1, $"{name}: and back where its caster looks");
            var plays = world.Plays.Count;
            world.Action = (9, 5000);
            Run(show, world, 2000);
            Assert.True(show.Holding == 0 && world.Holds.All(h => h.Stopped != null) && world.Plays.Count == plays, $"{name}: let go, nothing of it is left");
        }
    }

    [KilnTest]
    public void Fire_Breath_burns_on_until_it_is_let_go_wherever_its_caster_looks()
    {
        var (show, world) = Stage();
        var spell = Spell("fire-breath");
        world.Action = (7, 1000);
        world.ViewAt = (new WorldPosition(100, 1.6, 100), Vector3.UnitX);
        show.Cast(spell, Caster, Vector3.UnitX);
        Run(show, world, 1500);
        world.Action = (7, 2500);   // the held cast goes round
        Run(show, world, 1500);
        List<RecordingWorld.Played> Flames() => world.Plays.Where(p => p.Piece == "cone-flame").ToList();
        var level = Flames();
        Assert.True(level.Count >= 8 && level[0].At <= 20, $"it burns from the cast on: {level.Count}");
        for (var i = 1; i < level.Count; i++) Assert.True(level[i].At - level[i - 1].At <= 400, $"no gap after {level[i - 1].At} ms");
        Assert.True(level.All(f => f.Where.DistanceTo(new WorldPosition(100.45, 1.05, 99.62)) < 0.3), $"out of the hand: {level[0].Where}");
        var up = Vector3.Normalize(new Vector3(0, 1, 1));
        world.ViewAt = (new WorldPosition(100, 1.6, 100), up);
        Run(show, world, 1000);
        Assert.True(Vector3.Dot(Vector3.Transform(Vector3.UnitZ, Flames()[^1].Turn), up) > 0.99f, "where the caster looks by then, up too");
        var plays = world.Plays.Count;
        world.Action = null;
        Run(show, world, 2000);
        Assert.Equal(plays, world.Plays.Count, "nothing once it is let go");
        // a caster who falls while they breathe
        world.Action = (7, 9000);
        show.Cast(spell, Caster, Vector3.UnitX);
        Run(show, world, 100);
        plays = Flames().Count;
        show.Gone(Caster);
        Run(show, world, 2000);
        Assert.Equal(plays, Flames().Count, "and nothing of a caster who fell");
    }

    /// <summary>The game names the same action at every cast of one spell: what was let go must not come back as the held one.</summary>
    [KilnTest]
    public void A_held_spell_cast_again_soon_after_shows_again()
    {
        foreach (var (name, piece) in new[] { ("ice-beam", "beam-hold"), ("drain-life", "beam-siphon"), ("fire-breath", "cone-flame") })
        {
            var (show, world) = Stage();
            var spell = Spell(name);
            world.ViewAt = (new WorldPosition(100, 1.6, 100), Vector3.UnitX);
            int Seen() => world.Plays.Count(p => p.Piece == piece);
            for (var cast = 1; cast <= 3; cast++)
            {
                var before = Seen();
                world.Action = (7, cast * 2000);
                show.Cast(spell, Caster, Vector3.UnitX);
                Run(show, world, 1000);
                Assert.True(Seen() > before, $"{name}: cast {cast} is seen");
                world.Action = (0, cast * 2000 + 1000);   // idle
                Run(show, world, 100);
                before = Seen();
                Run(show, world, 400);
                Assert.True(show.Holding == 0 && Seen() == before, $"{name}: cast {cast} is let go");
            }
        }
    }

    [KilnTest]
    public void A_held_spell_only_tapped_does_not_go_on_while_its_caster_stands_idle()
    {
        foreach (var name in new[] { "ice-beam", "drain-life", "fire-breath" })
        {
            var (show, world) = Stage();
            world.ViewAt = (new WorldPosition(100, 1.6, 100), Vector3.UnitX);
            world.Action = (0, 1000);   // over before the show hears of the cast
            show.Cast(Spell(name), Caster, Vector3.UnitX);
            Run(show, world, LookShow.BeamSilenceMs + 200);
            var plays = world.Plays.Count;
            Assert.True(plays > 0, $"{name}: seen");
            Run(show, world, 3000);
            Assert.True(show.Holding == 0 && world.Plays.Count == plays, $"{name}: and gone");
        }
    }

    [KilnTest]
    public void A_last_blow_after_a_held_spell_was_let_go_does_not_light_it_again()
    {
        foreach (var name in new[] { "ice-beam", "drain-life", "fire-breath" })
        {
            var (show, world) = Stage();
            var spell = Spell(name);
            world.ViewAt = (new WorldPosition(100, 1.6, 100), Vector3.UnitX);
            world.Action = (7, 1000);
            show.Cast(spell, Caster, Vector3.UnitX);
            Run(show, world, 1000);
            world.Action = (0, 2000);
            show.Impact(spell, LookImpact.Hit, Caster, Bolt, Foe, default);
            Run(show, world, 20);
            var held = spell.Trace.Concat(spell.Place).Select(p => p.Piece).ToHashSet();
            // out of the hand: Ice Beam's lattice also grows on whom it struck
            int Seen() => world.Plays.Count(p => held.Contains(p.Piece) && p.Where.DistanceTo(world.Bodies[Caster]) < 3);
            var plays = Seen();
            Run(show, world, 1500);
            Assert.True(show.Holding == 0 && Seen() == plays, $"{name}: no beam of a caster who holds none");
        }
    }

    /// <summary>Cloudkill's zone hangs at the height of its caster's hand and keeps that height: the gas lies on the ground under it.</summary>
    [KilnTest]
    public void A_cloud_that_travels_keeps_to_the_ground()
    {
        var (show, world) = Stage();
        show.Signalled = spell => spell.Delivery == "zone";
        var spell = Spell("cloudkill");
        world.Bodies[Zone] = new WorldPosition(104, 1.5, 100);
        show.Zone(spell, Caster, Zone, world.Bodies[Zone]);
        Run(show, world, 20);
        Assert.Equal(spell.Place.Count, world.Holds.Count, "the gas and its front");
        foreach (var gas in world.Holds) Assert.True(Math.Abs(gas.Play.Where.Y - spell.Place.First(p => p.Piece == gas.Play.Piece).Up) < 0.01, $"on the ground: {gas.Play}");
        var body = world.Holds[0];
        var (last, hop) = (body.Play.Where.Y, 0.0);
        for (var ms = 10; ms <= 6000; ms += 10)
        {
            if (ms % 1000 == 0) world.Bodies[Zone] = new WorldPosition(104 + 0.8 * ms / 1000, 1.5, 100);
            if (ms == 2000) world.Floor = 1;   // a bank
            Run(show, world, 10);
            var y = body.Moves.Count > 0 ? body.Moves[^1].Y : body.Play.Where.Y;
            hop = Math.Max(hop, Math.Abs(y - last));
            last = y;
        }
        Assert.True(Math.Abs(last - 1 - spell.Place[0].Up) < 0.01, $"up on the bank: {last}");
        Assert.True(hop < 0.05, $"it rides up, it does not jump: {hop}");
        Assert.InRange(body.Moves[^1].X, 107.9, 108.9, "and on ahead");
    }

    /// <summary>Flaming Sphere goes straight at its foe, up a hill as fast as along it: the ball may not fall behind into the slope.</summary>
    [KilnTest]
    public void The_rolling_ball_keeps_up_with_its_zone_on_a_steep_slope()
    {
        var (show, world) = Stage();
        show.Signalled = spell => spell.Delivery == "zone";
        var spell = Spell("flaming-sphere");
        world.Bodies[Zone] = new WorldPosition(104, 0, 100);
        show.Zone(spell, Caster, Zone, world.Bodies[Zone]);
        Run(show, world, 20);
        var ball = world.Holds.Single();
        for (var step = 1; step <= 24; step++)   // a metre each quarter second, at 45 degrees
        {
            var up = step * 0.7071;
            world.Floor = up;
            world.Bodies[Zone] = new WorldPosition(104 + up, up, 100);
            Run(show, world, 250);
            Assert.InRange(ball.Moves[^1].Y - spell.Place[0].Up, up - 0.75, up + 0.01, $"step {step}: on the slope");
        }
    }

    [KilnTest]
    public void Blade_Barriers_swords_are_the_casters_not_the_foes()
    {
        var (show, world) = Stage();
        show.Impact(Words.Spells["blade-barrier"], LookImpact.Hit, Caster, Zone, Foe, default);
        Run(show, world, 1000);
        Assert.Equal(0, world.Plays.Count, "src/Impacts/GreaterConjuration.cs puts them on the caster");
    }

    [KilnTest]
    public void The_games_meteor_kicks_as_it_bursts()
    {
        var (show, world) = Stage();
        var meteor = new LookSpell("meteor", "event", "#ffffff", "copy") { Kick = "land" };
        show.Cast(meteor, Caster, Vector3.UnitX);
        Run(show, world, 1000);
        Assert.True(world.Kicks.Count == 1 && world.Kicks[0].At is >= 500 and <= 520, "with the burst's sound, half a second after the release");
    }

    [KilnTest]
    public void What_plays_once_as_a_status_appears_does_not_come_back()
    {
        var worn = CharacterEffects.Worn(Words).Where(l => l.Status == "word-of-recall-channel").ToList();
        var (flash, beat) = (worn[0], worn[1]);
        var plays = new List<long>();
        long? next = null;
        for (long now = 0; now < 30_000; now += 125)
        {
            var (play, then) = CharacterEffects.Schedule(flash, next, now);
            next = then;
            if (play) plays.Add(now);
        }
        Assert.True(plays.SequenceEqual(new long[] { 0 }), "once, however long the status lasts");
        plays.Clear();
        next = null;
        for (long now = 0; now < 30_000; now += 125)
        {
            var (play, then) = CharacterEffects.Schedule(beat, next, now);
            next = then;
            if (play) plays.Add(now);
        }
        Assert.True(plays.SequenceEqual(new long[] { 6000, 15000, 24000 }), "at 6 s and every 9 s after");
        // a piece with an end of its own is no loop: the shipped plates come once, and the guardians' circle again only as it ends
        foreach (var (status, piece, times) in new[] { ("mage-armor-ward", "kit-shell-plates", new long[] { 0 }), ("spirit-guardians-aura", "kit-sigil", [0, 34_000]) })
        {
            var look = CharacterEffects.Worn(LookData.Embedded(out _)).First(l => l.Status == status && l.Fx == piece);
            plays.Clear();
            next = null;
            for (long now = 0; now < 60_000; now += 125)
            {
                var (play, then) = CharacterEffects.Schedule(look, next, now);
                next = then;
                if (play) plays.Add(now);
            }
            Assert.True(plays.SequenceEqual(times), $"{status}: at {string.Join(", ", plays)} ms");
        }

        // what rides the caster after the start is the cast's: a buff reported on them later adds nothing
        var (show, world) = Stage();
        var veil = Words.Spells["greater-invisibility"];
        show.Cast(veil, Caster, Vector3.UnitX);
        Run(show, world, 2000);
        show.Impact(veil, LookImpact.Buff, Caster, Zone, Caster, default);
        Run(show, world, 100);
        Assert.Equal(1, world.Plays.Count(p => p.Piece == "aura-motes"));
    }

    [KilnTest]
    public void What_the_code_draws_today_gives_way_spell_by_spell()
    {
        var worn = CharacterEffects.Worn(Words);
        var mage = worn.Single(l => l.Status == "mage-armor-ward");
        Assert.True(mage.Fx == "kit-shell-ward" && mage.Height == LookShow.WornHeight && mage.Params != null, "the recipe's piece in place of the ward");
        Assert.Equal("ward-mage", mage.Today);
        var spirits = worn.Where(l => l.Status == "spirit-guardians-aura").Select(l => l.Fx).ToList();
        Assert.True(spirits.SequenceEqual(new[] { "spirit-halo", "kit-aura-motes" }), "what the recipe keeps, and what it adds");
        var haste = worn.Where(l => l.Status == "haste-quickened").ToList();
        Assert.True(haste.Count == 2 && haste.All(l => CharacterEffects.MovementPriority(l.Today) == 2), "both ranked as today's boots");
        var light = worn.Single(l => l.Status == "light-orb");
        Assert.True(light.Anchor == Slot.Head && light.At.Local.X > 0.4f, "a light stays beside the head");
        Assert.Equal("ward-flight", worn.Single(l => l.Status == "fly-flight").Fx, "a spell off the list keeps today's");
        Assert.Equal(CharacterEffects.Looks.Length, CharacterEffects.Worn(LookData.None).Count);

        Assert.True(DamageSpells.Traced(Words, "ray-of-frost", "ray-of-frost-trace"));
        Assert.True(!DamageSpells.Traced(Words, "thorn-lash", "thorn-tether"), "a recipe with no line of its own keeps the tether");
        Assert.True(!DamageSpells.Traced(Words, "lightning-bolt", "lightning-trace"), "off the list");
        Assert.True(HoldBindings.Worn(Words));
        Assert.True(!HoldBindings.Worn(LookData.None));
    }
}
