// SPDX-License-Identifier: MIT
// Tests of Orbital Strike's show (src/Impacts/OrbitalShow.cs) and of the parts it is made of (src/Show). They run offline
// (tests/Program.cs): the show plays on a stage that records what it is asked for. Only a game client shows how it looks.
using System.Numerics;
using System.Text.Json;
using Kiln;
using Kiln.Testing;
using Assert = Kiln.Testing.Assert;

namespace MoreSpells;

/// <summary>A stage that writes down what a show does. Also what tools/vfx-preview films (tests/OrbitalScore.cs).</summary>
internal sealed class RecordingStage(CameraPose eye, float fov, WorldPosition body) : IStage
{
    internal sealed class Played(long at, ScreenEffect effect, bool flash)
    {
        internal readonly long At = at;
        internal readonly ScreenEffect Effect = effect;
        internal readonly bool Flash = flash;
        internal long? Stopped;
        internal bool Immediate;
        /// <summary>When nothing of it is left on screen.</summary>
        internal double Gone => Stopped is { } s ? s + (Immediate ? 0 : 1000 * (Effect.FadeOut ?? 0)) : At + 1000 * Effect.Length!.Value;
    }

    internal readonly List<Played> Screens = [];
    internal readonly List<(long At, CameraOverride? Shot)> Shots = [];   // null: the view was given back
    internal readonly List<(long At, string Cue, double Volume)> Sounds = [];
    internal long Now;
    internal int Drops;
    internal bool Refuses;
    private readonly FlashGate _gate = new();

    public bool MovesCamera { get; init; } = true;
    public bool Flashes { get; init; } = true;
    public bool Filming => !Refuses && Shots.Count > 0 && Shots[^1] is (var at, { } shot) && Now < at + shot.Duration.TotalMilliseconds;
    internal WorldPosition Feet { get; set; } = body;
    internal CameraPose? Natural;   // null: the game can't tell
    internal bool Blind;

    public ScreenHandle Screen(ScreenEffect effect, bool flash = false)
    {
        Assert.Equal(0, effect.Problems().Count, string.Join("; ", effect.Problems()));
        Assert.True(effect.Length is > 0 and < 12, "every screen effect ends by itself");
        if (flash && (!Flashes || !_gate.Take(Now))) return ScreenHandle.None;
        Screens.Add(new Played(Now, effect, flash));
        return new ScreenHandle((uint)Screens.Count);
    }

    public void Stop(ScreenHandle h, bool immediate = false)
    {
        if (h == ScreenHandle.None || Screens[(int)h.Value - 1] is not { Stopped: null } played || played.Gone <= Now) return;
        (played.Stopped, played.Immediate) = (Now, immediate);
    }

    public bool Shoot(CameraOverride shot)
    {
        if (!MovesCamera) return false;
        Assert.True(shot.Duration > TimeSpan.Zero && shot.InputPolicy == CameraInputPolicy.VisualOnly && shot.Mode == null, "a shot of its own length, of the picture alone");
        Assert.True((shot.Blend?.In ?? default) + (shot.Blend?.Out ?? default) <= shot.Duration, "room for both blends");
        Assert.True(shot.Path == null || shot.Lens == null && shot.Path.Keys.Count <= 256, "what Kiln takes in one request");
        Shots.Add((Now, shot));
        return true;
    }

    public void Release()
    {
        if (Filming) Shots.Add((Now, null));
    }

    public SoundHandle Hear(string cue, double volume = 1)
    {
        Sounds.Add((Now, cue, volume));
        return SoundHandle.None;
    }

    public void Stop(SoundHandle h) { }

    public void Drop(bool immediate = false)
    {
        Drops++;
        for (var i = 1; i <= Screens.Count; i++) Stop(new ScreenHandle((uint)i), immediate);
        Release();
    }

    public WorldPosition? Body() => Feet;
    public (CameraPose? Pose, float Fov) Seen() => Blind ? default : (eye, fov);
    public CameraPose? Own() => Natural ?? eye;
}

public sealed class OrbitalShowTests
{
    private static readonly WorldPosition Center = new(3718.5, 1093, 1447);
    private const int Frame = 16;

    private static CameraPose View(double x, double y, double z, double yaw, double pitch) =>
        new(new WorldPosition(Center.X + x, Center.Y + y, Center.Z + z), OrbitalShow.Turn(yaw, pitch));

    private static WorldPosition Feet(double metres) => Center with { Z = Center.Z - metres };

    /// <summary>A caster or a bystander at <paramref name="metres"/>, the camera behind them, looking at the blast.</summary>
    private static RecordingStage Stage(double metres, bool camera = true, bool flashes = true) =>
        new(View(0.6, 3, -metres - 4.5, 0, 0.2), 60, Feet(metres)) { MovesCamera = camera, Flashes = flashes };

    /// <summary>Plays a strike to its end, or until <paramref name="offAt"/>; <paramref name="each"/> runs before every step.</summary>
    private static OrbitalShow Play(RecordingStage stage, bool rides, long offAt = long.MaxValue, int late = 0, Action<long>? each = null)
    {
        var show = new OrbitalShow(stage);
        long impact = OrbitalStrike.ImpactMs + late, end = impact + 9000;
        bool struck = false, off = false;
        show.Hear(new ShowNote(7, ShowCue.Start, Center, rides), 0);
        for (long now = 0; now <= end; now += Frame)
        {
            stage.Now = now;
            each?.Invoke(now);
            if (!off && now >= offAt) { off = true; show.Hear(new ShowNote(7, ShowCue.Off, Center, rides), now); }
            if (!struck && !off && now >= impact) { struck = true; show.Hear(new ShowNote(7, ShowCue.Impact, Center, rides), now); }
            show.Step(now);
        }
        return show;
    }

    [KilnTest]
    public void Beats_run_once_and_in_order_however_late_the_tick_is()
    {
        var log = "";
        var beats = new Beats().At(300, () => log += "c").At(100, () => log += "a").At(300, () => log += "d").At(200, () => log += "b");
        beats.Play(99);
        Assert.Equal("", log);
        beats.Play(100);
        beats.Play(100);
        Assert.Equal("a", log);
        beats.Play(5000);
        beats.Play(9000);
        Assert.True(log == "abcd" && beats.Done, log);
    }

    [KilnTest]
    public void Eases_start_and_end_where_they_should_and_never_turn_back()
    {
        foreach (var ease in new Func<double, double>[] { Ease.Soft, Ease.Softer })
        {
            Assert.True(ease(0) == 0 && ease(1) == 1 && ease(-3) == 0 && ease(7) == 1 && ease(double.NaN) == 0);
            for (var i = 1; i <= 100; i++) Assert.True(ease(i / 100d) >= ease((i - 1) / 100d));
            Assert.InRange(ease(0.5), 0.5 - 1e-9, 0.5 + 1e-9);
        }
    }

    [KilnTest]
    public void No_second_ever_holds_more_than_three_flashes()
    {
        var gate = new FlashGate();
        var shown = Enumerable.Range(0, 400).Select(i => i * 37L).Where(gate.Take).ToList();
        Assert.True(shown.Count > 30 && shown.All(at => shown.Count(x => x >= at && x - at <= 1000) <= 3));
        foreach (var metres in new[] { 5.0, 75, 150 })
        {
            var stage = Stage(metres);
            Play(stage, rides: true);
            // the black of the cut counts as one too
            var flashes = stage.Screens.Where(s => s.Flash || s.Effect.Fill is { Amount: 1 }).Select(s => s.At).ToList();
            Assert.True(flashes.Count >= 3 && flashes.All(at => flashes.Count(x => x >= at && x - at <= 1000) <= 3), $"{metres} m: {string.Join(", ", flashes)}");
        }
    }

    [KilnTest]
    public void It_fades_with_distance_and_the_front_arrives_later_further_out()
    {
        Assert.True(OrbitalShow.Share(0) == 1 && OrbitalShow.Share(OrbitalShow.Near) == 1 && OrbitalShow.Share(OrbitalShow.Far) == 0);
        Assert.True(OrbitalShow.Share(double.NaN) == 0 && OrbitalShow.Share(double.PositiveInfinity) == 0);
        for (var metres = 5; metres < 300; metres += 5)
        {
            Assert.True(OrbitalShow.Share(metres) <= OrbitalShow.Share(metres - 5));
            Assert.True(OrbitalShow.FrontMs(metres) >= OrbitalShow.FrontMs(metres - 5) && double.IsFinite(OrbitalShow.FrontMs(metres)));
        }
        Assert.InRange(OrbitalShow.FrontMs(75), 600, 750, "a caster at 75 m feels it well after the flash");
        var (near, far) = (Stage(40), Stage(200));
        Play(near, rides: false);
        Play(far, rides: false);
        Assert.True(near.Shots[^1].Shot!.Shake!.AmplitudeMetres > 3 * far.Shots[^1].Shot!.Shake!.AmplitudeMetres);
        Assert.True(near.Sounds[^1].Volume > far.Sounds[^1].Volume && near.Sounds[^1].At < far.Sounds[^1].At);
        var away = Stage(400);
        Play(away, rides: false);
        Assert.True(away.Shots.Count == 0 && away.Screens.All(s => s.Effect.Strength == 0), "nothing reaches a player that far away");
    }

    [KilnTest]
    public void A_caster_far_away_gets_their_whole_show_but_no_dust()
    {
        foreach (double metres in new[] { 0, 30, 60, 75, OrbitalShow.CasterFar })
            Assert.True(OrbitalShow.Share(metres, true) == OrbitalShow.Share(metres) && OrbitalShow.FrontMs(metres, true) == OrbitalShow.FrontMs(metres), "close by, as for everyone");
        for (var metres = 5; metres <= OrbitalStrike.Reach + 20; metres += 5)
            Assert.True(OrbitalShow.FrontMs(metres, true) >= OrbitalShow.FrontMs(metres - 5, true), "further out is later");
        Assert.InRange(OrbitalShow.FrontMs(OrbitalStrike.Reach, true), 2000, 4000, "the thunder is heard after the flash, while they still look");
        foreach (var metres in new[] { 150.0, 280, OrbitalStrike.Reach })
        {
            var (here, far) = (Stage(OrbitalShow.CasterFar), Stage(metres));
            Play(here, rides: true);
            var show = Play(far, rides: true);
            Assert.True(show.Idle && !far.Filming && far.Screens.All(s => s.Gone < far.Now), "everything is given back");
            Assert.True(far.Shots[0].Shot!.Path != null && far.Screens.Count == here.Screens.Count, "they ride too");
            Assert.Equal(string.Join(' ', here.Sounds), string.Join(' ', far.Sounds.Select((s, i) => (i == 2 ? here.Sounds[2].At : s.At, s.Cue, s.Volume))));
            Assert.Equal(here.Shots.Count, far.Shots.Count);
            foreach (var (a, b) in here.Screens.Zip(far.Screens))
                if (a.Effect.Fill?.Color == OrbitalShow.Dust(1).Fill!.Color) Assert.True(Math.Abs(b.Effect.Strength!.Value - OrbitalShow.Share(metres)) < 1e-6, "dust only where the wall comes");
                else Assert.True(a.At == b.At && a.Effect.Strength == b.Effect.Strength, "as from 100 m");
        }
    }

    [KilnTest]
    public void The_ride_from_far_away_is_as_smooth_for_its_length()
    {
        double Jerk(double metres, out double turn)
        {
            var keys = OrbitalShow.Ride(View(0, 3, -metres, 0, 0), 60, Center).Path!.Keys;
            double speed = 0, most = 0;
            turn = 0;
            for (var i = 1; i < keys.Count; i++)
            {
                var (a, b) = (keys[i - 1], keys[i]);
                var s = (b.At - a.At).TotalSeconds;
                var now = b.Pose.Position.DistanceTo(a.Pose.Position) / s;
                (most, speed) = (Math.Max(most, Math.Abs(now - speed)), now);
                turn = Math.Max(turn, 2 * Math.Acos(Math.Min(1, Math.Abs(Quaternion.Dot(a.Pose.Rotation, b.Pose.Rotation)))) * 180 / Math.PI / s);
                Assert.True(b.Pose.Position.Y >= keys[0].Pose.Position.Y - 0.5 || b.At.TotalMilliseconds > OrbitalStrike.PulseMs, "it never dips into the land on the way");
            }
            Assert.True(keys[^1].Pose.Position.DistanceTo(Center) < 24, "it ends just over the target");
            return most;
        }
        var near = Jerk(100, out _);
        Assert.True(Jerk(OrbitalStrike.Reach, out var turn) < near * OrbitalStrike.Reach / 100 * 1.1 && turn < 330, $"{turn:0} degrees a second");
    }

    [KilnTest]
    public void The_ride_starts_at_the_players_own_view_and_follows_the_star_without_a_jolt()
    {
        foreach (var (x, y, z, yaw, pitch) in new[] { (0.6, 3.0, -79.5, 0.0, 0.2), (3, 2.5, 1, 2.5, -0.9), (-60, 45, 80, 2.4, -0.4), (70, -38, -70, -0.8, 0.5), (99, 3, 4, 1.6, 0) })
        {
            var seen = View(x, y, z, yaw, pitch);
            var ride = OrbitalShow.Ride(seen, 60, Center);
            var keys = ride.Path!.Keys;
            Assert.True(keys[0].At == TimeSpan.Zero && keys[0].Pose.Position.DistanceTo(seen.Position) < 1e-3, "it starts where the player is looking from");
            Assert.True(Math.Abs(Quaternion.Dot(keys[0].Pose.Rotation, seen.Rotation)) > 0.99999f && keys[0].FieldOfViewDegrees == 60, "and at");
            Assert.InRange(ride.Duration.TotalMilliseconds, OrbitalStrike.ImpactMs + 300, OrbitalStrike.ImpactMs + 1500);
            double speed = 0;
            for (var i = 1; i < keys.Count; i++)
            {
                var (a, b) = (keys[i - 1], keys[i]);
                var s = (b.At - a.At).TotalSeconds;
                Assert.True(s > 0 && b.At.TotalMilliseconds <= OrbitalStrike.ImpactMs);
                var now = b.Pose.Position.DistanceTo(a.Pose.Position) / s;
                Assert.True(Math.Abs(now - speed) < 40, $"no jerk at {b.At.TotalSeconds:0.00} s: {speed:0} to {now:0} m/s");
                speed = now;
                var turn = 2 * Math.Acos(Math.Min(1, Math.Abs(Quaternion.Dot(a.Pose.Rotation, b.Pose.Rotation)))) * 180 / Math.PI / s;
                Assert.True(turn < 330, $"no whip at {b.At.TotalSeconds:0.00} s: {turn:0} degrees a second");
                Assert.True(Math.Abs(b.FieldOfViewDegrees!.Value - a.FieldOfViewDegrees!.Value) / s < 130, "nor in the lens");
                if (b.At.TotalMilliseconds >= OrbitalStrike.PulseMs)
                    Assert.True(b.Pose.Position.Y - Center.Y - OrbitalStrike.PulseHeight((long)b.At.TotalMilliseconds) >= OrbitalShow.ChaseGap - 0.01, "always behind the star");
            }
            var last = keys[^1].Pose;
            Assert.True(Vector3.Transform(Vector3.UnitZ, last.Rotation).Y < -0.95f && last.Position.DistanceTo(Center) < 24, "it ends just over the target, looking down");
        }
    }

    [KilnTest]
    public void The_whole_show_gives_everything_back_by_itself()
    {
        foreach (var rides in new[] { true, false })
        foreach (var late in new[] { 0, 350, 2500 })
        {
            var stage = Stage(75);
            var show = Play(stage, rides, late: late);
            Assert.True(show.Idle && !stage.Filming, "the camera is the player's again");
            Assert.True(stage.Screens.All(s => s.Gone < stage.Now), "and nothing is left on the screen");
            Assert.Equal(rides, stage.Shots[0].Shot!.Path != null, "only the caster leaves their body");
            Assert.Equal(rides, stage.Sounds.Any(s => s.Cue == "orbital-ride"));
            var impact = OrbitalStrike.ImpactMs + late;
            Assert.True(stage.Shots.Where(s => s.At > impact + 200).All(s => s.Shot is { Path: null }), "after the blast they look where they like");
            var black = stage.Screens.Where(s => s.Effect.Fill is { Color: "#000000" }).ToList();
            Assert.True(rides ? black.Count == 1 && black[0].Gone - black[0].At < 700 : black.Count == 0, "the cut is a blink");
        }
    }

    [KilnTest]
    public void Everyone_hears_the_blow_at_contact_and_the_front_as_it_arrives()
    {
        foreach (var rides in new[] { true, false })
        foreach (var metres in new[] { 20, 75, 150 })
        {
            var stage = Stage(metres);
            Play(stage, rides);
            Assert.Equal(rides ? "orbital-ride orbital-blow orbital-front" : "orbital-blow orbital-front", string.Join(' ', stage.Sounds.Select(s => s.Cue)));
            var (blow, front) = (stage.Sounds[^2], stage.Sounds[^1]);
            Assert.InRange(blow.At, OrbitalStrike.ImpactMs, OrbitalStrike.ImpactMs + Frame);
            var arrives = OrbitalStrike.ImpactMs + Math.Max((rides ? OrbitalShow.BlackAfterMs : 0) + 60, OrbitalShow.FrontMs(metres) - OrbitalShow.FrontSwellMs);
            Assert.InRange(front.At, (long)arrives - 1, (long)arrives + 2 * Frame);
            Assert.True(blow.Volume == front.Volume && Math.Abs(blow.Volume - OrbitalShow.Share(metres, rides)) < 1e-9, "both fade with the distance");
        }
        var stopped = Stage(75);
        Play(stopped, rides: true, offAt: 4000);
        Assert.True(stopped.Sounds.Count == 1, "no blow without an impact");
    }

    [KilnTest]
    public void A_strike_that_stops_gives_the_view_back_at_once()
    {
        for (var off = 0; off < OrbitalStrike.ImpactMs + 3000; off += 160)
        {
            var stage = Stage(60);
            var show = Play(stage, rides: true, offAt: off);
            if (off >= OrbitalStrike.ImpactMs + Frame) continue;   // the impact was told first
            Assert.True(show.Idle && !stage.Filming && stage.Drops >= 2, $"off at {off} ms");
            Assert.True(stage.Screens.All(s => s.At <= off + Frame && s.Gone <= off + 600), $"off at {off} ms: the screen clears");
        }
        // a server that is never heard from again
        var lost = Stage(60);
        Assert.True(Play(lost, rides: true, late: 100_000).Riding == false && !lost.Filming && lost.Screens.All(s => s.Gone < OrbitalStrike.ImpactMs + 2000));
    }

    [KilnTest]
    public void A_teleport_or_a_refused_camera_ends_the_ride()
    {
        var moved = Stage(75);
        Play(moved, rides: true, each: now => { if (now > 3000) moved.Feet = Feet(20); });
        var back = moved.Shots.First(s => s.Shot == null);
        Assert.InRange(back.At, 3000, 3040);
        Assert.True(moved.Screens.All(s => s.Effect.Fill is not { Color: "#000000" }), "no cut without a ride");
        var refused = Stage(75);
        refused.Refuses = true;   // another mod holds the camera
        Play(refused, rides: true);
        Assert.True(refused.Screens.Count > 4 && refused.Screens.All(s => s.Effect.Fill is not { Color: "#000000" }));
        var blind = Stage(75);
        blind.Blind = true;       // no frame to start from
        Play(blind, rides: true);
        Assert.True(blind.Shots.Count == 0 && blind.Screens.Count > 4 && blind.Sounds.All(s => s.Cue != "orbital-ride"));
    }

    [KilnTest]
    public void Each_player_can_turn_off_the_camera_and_the_flashes()
    {
        var still = Stage(75, camera: false);
        Play(still, rides: true);
        Assert.True(still.Shots.Count == 0 && still.Screens.Count > 4, "no camera at all, the screen as ever");
        var calm = Stage(75, flashes: false);
        Play(calm, rides: true);
        Assert.True(calm.Screens.All(s => !s.Flash));
        foreach (var s in calm.Screens.Where(s => s.Effect is { Fill: not null } or { Exposure: > 0.3f }))
            Assert.True((s.Effect.FadeIn ?? 0) >= 0.3f || s.Effect.Fill == null, "what is left comes slowly");
        Assert.True(calm.Shots[0].Shot!.Path != null, "the camera is a choice of its own");
    }

    [KilnTest]
    public void The_player_lands_looking_at_the_blast()
    {
        Assert.Null(OrbitalShow.Landing(View(0, 3, -79, 0.1, 0.1), Center), "they look at it already: their own view, at once");
        var turned = Assert.NotNull(OrbitalShow.Landing(View(0, 3, -79, 2.8, -0.3), Center), "they turned away during the ride");
        Assert.True(turned.Position.DistanceTo(View(0, 3, -79, 0, 0).Position) < 1e-6 && Vector3.Transform(Vector3.UnitZ, turned.Rotation).Z > 0.9f);
        var stage = Stage(75);
        stage.Natural = View(0.6, 3, -79.5, 2.8, 0);
        Play(stage, rides: true);
        Assert.True(stage.Shots[^1].Shot is { Path.Keys.Count: 1, Blend: { Out.TotalMilliseconds: > 1000 } } && !stage.Filming, "it turns back to where they look, slowly");
    }

    [KilnTest]
    public void The_camera_is_asked_for_one_shot_at_a_time_and_always_handed_back()
    {
        var log = "";
        var answers = new Queue<TaskCompletionSource<CameraResult>>();
        var lease = new CameraLease(9, CameraEndpoint.Local, default, 1);
        Task<CameraResult> Ask(string what) { log += what; var t = new TaskCompletionSource<CameraResult>(); answers.Enqueue(t); return t.Task; }
        CameraHold Hold() { log = ""; answers.Clear(); return new CameraHold(s => Ask($"set{s.Priority} "), (_, s) => Ask($"update{s.Priority} "), l => Ask($"end{l.Value} "), _ => log += "refused "); }
        void Answer(bool ok, CameraReason why = CameraReason.None, bool shown = false) =>
            answers.Dequeue().SetResult(new CameraResult(ok, ok ? null : "no", why, lease, 1, ok ? CameraCommitScope.ClientFrame : CameraCommitScope.None, shown));
        CameraOverride Shot(int n) => new(Lens: new CameraLens(50), Duration: TimeSpan.FromSeconds(2), Priority: n);

        var hold = Hold();
        hold.Shoot(Shot(1), 0);
        hold.Shoot(Shot(2), 10);
        hold.Shoot(Shot(3), 20);
        Assert.Equal("set1 ", log);
        Answer(true);
        hold.Step(30);
        Assert.Equal("set1 update3 ", log, "the newest shot goes out once the first was answered");
        hold.Release(40);
        Assert.True(log == "set1 update3 " && hold.Busy);
        Answer(true);
        hold.Step(50);
        Assert.Equal("set1 update3 end9 ", log, "given back as soon as the answer names the lease");
        hold.Shoot(Shot(4), 60);
        Assert.Equal("set1 update3 end9 ", log, "and not taken again before it has blended out");
        Answer(true);
        hold.Step(70);
        Assert.Equal("set1 update3 end9 set4 ", log);
        Answer(true);
        hold.Step(80);
        hold.Step(2100);
        Assert.False(hold.Busy, "a lease that ran out needs no end");
        hold.Release(2110);
        hold.Shoot(Shot(5), 2120);
        Assert.Equal("set1 update3 end9 set4 set5 ", log);

        hold = Hold();
        hold.Shoot(Shot(1), 0);
        Answer(false, CameraReason.Busy);
        hold.Step(10);
        Assert.True(log == "set1 refused " && !hold.Busy, "another mod's camera is left alone");
        hold = Hold();
        hold.Shoot(Shot(1), 0);
        Answer(false, CameraReason.FrameFault, shown: true);
        hold.Step(10);
        Assert.Equal("set1 refused end9 ", log, "what may have shown is ended");

        // a jump's rush takes the view from a kick (BlinkLooks.Begin)
        hold = Hold();
        Assert.True(hold.HandOver(0, out var free) && free.Value == 0, "nothing shows: the rush asks for a camera of its own");
        hold.Shoot(Shot(1), 0);
        hold.Shoot(Shot(2), 5);
        Assert.False(hold.HandOver(10, out _), "the kick is on its way: a step later");
        Answer(true);
        Assert.True(hold.HandOver(20, out var kicked) && kicked == lease, "the rush gets the kick's camera");
        Assert.True(log == "set1 " && !hold.Busy, "the shot that waited is dropped, and nothing blends back first");
        hold.Release(30);
        hold.Step(3000);
        Assert.Equal("set1 ", log, "it never ends the camera it gave away");
        hold.Shoot(Shot(3), 3010);
        Answer(true);
        hold.Step(3020);
        Assert.True(hold.HandOver(6000, out var over) && over.Value == 0, "a kick that ran out leaves nothing to take");
        hold.Shoot(Shot(4), 6010);
        Answer(true);
        hold.Step(6020);
        hold.Release(6030);
        Assert.False(hold.HandOver(6040, out _), "a view that blends back is waited for");
        Answer(true);
        Assert.True(hold.HandOver(6050, out var back) && back.Value == 0);
        Assert.True(BlinkLooks.KickEnded(CameraReason.UnknownLease) && !BlinkLooks.KickEnded(CameraReason.Busy), "another mod's camera is not asked for again");
    }

    [KilnTest]
    public void A_game_without_a_part_of_the_camera_gets_the_rest()
    {
        var ride = OrbitalShow.Ride(View(0, 3, -79, 0, 0), 60, Center);
        var kick = OrbitalShow.AfterShot(75, 60, true)!;
        Assert.True(Stagecraft.Fit(ride, _ => true) == ride && Stagecraft.Fit(ride, _ => false) == null && Stagecraft.Fit(kick, _ => false) == null);
        Assert.True(Stagecraft.Fit(ride, row => row != Stagecraft.FovRow)!.Path!.Keys.All(k => k.FieldOfViewDegrees == null));
        Assert.True(Stagecraft.Fit(kick, row => row != Stagecraft.FovRow) is { Lens: null, Shake: not null });
        Assert.True(Stagecraft.Fit(kick, row => row != Stagecraft.ShakeRow) is { Lens: not null, Shake: null });
    }

    [KilnTest]
    public void The_note_crosses_the_wire_unchanged()
    {
        foreach (var cue in Enum.GetValues<ShowCue>())
        {
            var note = new ShowNote(42, cue, new WorldPosition(1234.5, -12.25, 9876.125), cue == ShowCue.Start);
            var w = new NetWriter();
            note.Encode(w);
            var r = new NetReader(w.ToArray());
            Assert.Equal(note, ShowNote.Decode(ref r));
        }
    }

    /// <summary>The rings of the lance (blocks/orbital-strike.json, passed in offline) break as the star passes them.</summary>
    public static void Each_ring_breaks_as_the_star_passes_it(string strikeJson)
    {
        using var doc = JsonDocument.Parse(strikeJson, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        var (rings, shards) = (new List<(double, double)>(), new List<(double, double)>());
        foreach (var p in doc.RootElement.GetProperty("vfx").GetProperty("orbital-column").GetProperty("particles").EnumerateArray())
        {
            var c = p.GetProperty("shader").GetProperty("constants").EnumerateArray().Select(x => x.GetDouble()).ToArray();
            if (c[0] is not (2 or 9)) continue;
            var delay = p.GetProperty("delay").GetDouble();
            (c[0] == 2 ? rings : shards).Add((c[1], c[2]));
            var ms = OrbitalStrike.BeamMs + 1000 * (c[0] == 2 ? delay + c[5] : delay);
            Assert.InRange(OrbitalStrike.PulseHeight((long)Math.Round(ms)), c[2] - 1.5, c[2] + 1.5, $"the ring at {c[2]} m breaks at {ms:0} ms");
        }
        Assert.True(rings.Count >= 5 && rings.SequenceEqual(shards), $"{rings.Count} rings, each with its shards");
    }
}
