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
    internal double? Floor = 0;
    internal int Busy;
    internal long Now;

    public WorldPosition? Feet(EntityId who) => Bodies.TryGetValue(who, out var at) ? at : null;
    public bool Here(EntityId caster) => Bodies.ContainsKey(caster) && !Dead.Contains(caster);
    public float? Facing(EntityId who) => 0;
    public WorldPosition? Aim(EntityId caster, float range) => AimAt;

    public bool Ground(WorldPosition from, float down, out WorldPosition? ground)
    {
        ground = null;
        if (Busy > 0) { Busy--; return false; }
        if (Floor is { } y && from.Y - y >= 0 && from.Y - y <= down) ground = new WorldPosition(from.X, y, from.Z);
        return true;
    }

    public void Play(LookPart part, WorldPosition at, Quaternion turn, float scale, TimeSpan? lifetime) =>
        Plays.Add(new Played(Now, part.Piece, at, turn, scale, lifetime, default, default));
    public void PlayOn(LookPart part, EntityId on, Slot slot, float height, TimeSpan lifetime) =>
        Plays.Add(new Played(Now, part.Piece, default, Quaternion.Identity, 1, lifetime, on, slot));
    public void Kick(LookSpell spell, WorldPosition at) => Kicks.Add((Now, spell.Name, at));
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
        foreach (var (row, at, ahead) in new[] { (spikes[0], 90, 2.0), (spikes[1], 190, 4.6), (spikes[2], 310, 8.0) })
        {
            Assert.True(row.At >= at && row.At <= at + 20, $"at {at} ms, not {row.At}");
            Assert.True(Near(row.Where, 100 + ahead, 0, 100), $"{ahead} m ahead toward +x, on the ground: {row.Where}");
            Assert.True(Vector3.Transform(Vector3.UnitZ, row.Turn).X > 0.99f, "turned with the caster");
        }
        var frost = world.Plays.Single(p => p.Piece == "ground-frost");
        Assert.True(frost.At >= 160 && Near(frost.Where, 105, 0, 100), "the frost 5 m ahead at 160 ms");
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

    [KilnTest]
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
}
