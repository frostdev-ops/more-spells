// SPDX-License-Identifier: MIT
// What Orbital Strike does to the players who are there: their view, their screen and the sounds only they hear. The spell itself, its
// particles and its positional sounds stay with the server (OrbitalStrike.cs).
//
// The caster rides the weapon. As the eclipse opens, their view leaves the body and climbs to a perch above the black star, looks down
// the lance at the target, holds its breath with it, then falls after the star, 21 m behind it at the end. A cut to black hides the
// moment of contact; they are back in their body for the flash, and the shock front reaches them when its wall of dust does.
// Everyone else within about 200 m stays in their body and sees the light go out of the day, the flash, and the front arrive.
//
// How a game learns of it: three notes on the channel more-spells:show (Kiln.Network, not required). Start as the clock starts, Impact when
// the crater really opens (a slow terrain job can hold it back), Off when the server stops the strike. The host's own game gets them
// through Client.Post. Each game then runs its own Beats, so nothing here depends on a steady connection.
//
// It gives the camera back in every case: each request has a length, Off and a body that moves (a teleport, a fall) end the ride, and
// a camera another mod holds is left alone. Settings and limits: Stagecraft.cs.
//
// The maths (Ride, Screens, AfterShot...) is free of the game, so the tests and tools/vfx-preview use exactly what a player gets.
//
// Register on both sides from the mod's OnLoad, after BlinkLooks (which reads the settings): OrbitalShow.Register(this);
using System.Numerics;
using Kiln;

namespace MoreSpells;

internal enum ShowCue : byte { Start = 1, Impact = 2, Off = 3 }

/// <summary>Server to a player near the strike: what just happened at <see cref="Center"/>. <see cref="Rides"/>: it is their own cast.</summary>
internal sealed record ShowNote(uint Seq, ShowCue Cue, WorldPosition Center, bool Rides) : INetMessage<ShowNote>
{
    public void Encode(NetWriter w) => w.UInt32(Seq).Byte((byte)Cue).Position(Center).Byte(Rides ? (byte)1 : (byte)0);
    public static ShowNote Decode(ref NetReader r) => new(r.UInt32(), (ShowCue)r.Byte(), r.Position3(), r.Byte() != 0);
}

internal sealed class OrbitalShow
{
    internal const string Channel = "more-spells:show";

    // ------------------------------------------------------------------------------------------------ the numbers -----
    // The beats themselves (BeamMs, HushMs, PulseMs, ImpactMs) are OrbitalStrike's.

    /// <summary>The ride: when the view leaves the body, when it is up, how high over the target and how far behind the axis.</summary>
    internal const double LeaveMs = 750, PerchedMs = 2600, PerchHeight = 172, PerchBack = 40;
    /// <summary>How far behind the star the view is at the moment of contact, and how far off its axis.</summary>
    internal const double ChaseGap = 21, ChaseBack = 6.5;
    /// <summary>The lens, in degrees: looking down the lance, holding still, falling.</summary>
    internal const double LanceFov = 58, HushFov = 40, FallFov = 104;
    internal const int KeyEveryMs = 50;
    /// <summary>The cut: black closes this long before contact and lifts this long after it.</summary>
    internal const int BlackBeforeMs = 90, BlackAfterMs = 130;
    /// <summary>The longest the black waits for a late impact.</summary>
    internal const int BlackHoldMs = 400;
    /// <summary>A body that moves this far during the ride (metres) gets its view back.</summary>
    internal const double StrayMetres = 12;
    /// <summary>The shock front (orbital.hlsl FRONT): where it starts, its first speed and how far it runs, in metres.</summary>
    internal const double FrontStart = 14, FrontSpeed = 110, FrontReach = 190;
    /// <summary>The front's sound swells for this long, so that its peak and the dust arrive together.</summary>
    internal const int FrontSwellMs = 67;
    /// <summary>Full effect up to Near metres from the target, none from Far.</summary>
    internal const double Near = 60, Far = 260;
    /// <summary>How much wider the lens is thrown when the front arrives (degrees), and how far it shakes the view (metres).</summary>
    internal const double FrontPush = 13, FrontShake = 0.42;

    /// <summary>How much of it reaches a player <paramref name="metres"/> from the target: 1 to 0.</summary>
    internal static double Share(double metres) => double.IsFinite(metres) ? 1 - Ease.Soft((metres - Near) / (Far - Near)) : 0;

    /// <summary>A caster further out than this gets the show as from here: however far they cast, it is their strike.</summary>
    internal const double CasterFar = 100;

    /// <summary>The same for one player: <paramref name="rides"/>, it is their own strike.</summary>
    internal static double Share(double metres, bool rides) => Share(rides ? Math.Min(metres, CasterFar) : metres);

    /// <summary>The wall of dust stops at <see cref="FrontReach"/>. Past this distance only its thunder goes on to the caster, at the speed of sound.</summary>
    private const double Outrun = 150, SoundSpeed = 340;

    /// <summary>When the front reaches a player, in milliseconds after contact.</summary>
    internal static double FrontMs(double metres, bool rides) => !rides || !(metres > Outrun) ? FrontMs(metres)
        : FrontMs(Outrun) + (metres - Outrun) / SoundSpeed * 1000;

    /// <summary>When the wall of dust reaches a player, in milliseconds after contact.</summary>
    internal static double FrontMs(double metres) => metres <= FrontStart ? 0
        : -FrontReach / FrontSpeed * Math.Log(1 - Math.Min(metres - FrontStart, FrontReach - 5) / FrontReach) * 1000;

    // -------------------------------------------------------------------------------------------------- the camera -----

    /// <summary>A view from <paramref name="eye"/> to <paramref name="to"/> as turn and tilt (radians; tilt up is positive).</summary>
    internal static (double Yaw, double Pitch) Aim(Vector3 eye, Vector3 to)
    {
        var d = to - eye;
        return (Math.Atan2(d.X, d.Z), Math.Atan2(d.Y, Math.Sqrt(d.X * d.X + d.Z * d.Z)));
    }

    internal static Quaternion Turn(double yaw, double pitch) => Quaternion.CreateFromYawPitchRoll((float)yaw, (float)-pitch, 0);

    private static Vector3 From(WorldPosition center, WorldPosition p) =>
        new((float)(p.X - center.X), (float)(p.Y - center.Y), (float)(p.Z - center.Z));

    private static WorldPosition At(WorldPosition center, double x, double y, double z) => new(center.X + x, center.Y + y, center.Z + z);

    /// <summary>The caster's ride, from the view they have (<paramref name="seen"/>) to just behind the star at contact.</summary>
    internal static CameraOverride Ride(CameraPose seen, float fov, WorldPosition center)
    {
        var eye = From(center, seen.Position);
        var (yaw0, pitch0) = Aim(default, Vector3.Transform(Vector3.UnitZ, seen.Rotation));
        double away = Math.Sqrt(eye.X * eye.X + eye.Z * eye.Z), behind = Math.Atan2(eye.X, eye.Z);
        double beam = OrbitalStrike.BeamMs, hush = OrbitalStrike.HushMs, pulse = OrbitalStrike.PulseMs, impact = OrbitalStrike.ImpactMs;
        var keys = new List<CameraKey>();
        for (double t = 0; t <= impact; t += KeyEveryMs)
        {
            var up = Ease.Softer(Ease.Over(t, LeaveMs, PerchedMs));
            var fall = Ease.Over(t, pulse, impact);
            // where it is: up and round to the perch, a breath higher as everything goes quiet, then down after the star
            var bearing = behind + 0.10 * up + 0.46 * Ease.Soft(Ease.Over(t, beam - 300, beam + 1900));
            var perch = PerchHeight + 3 * Ease.Soft(Ease.Over(t, PerchedMs, PerchedMs + 1300)) + 6 * Ease.Soft(Ease.Over(t, hush, hush + 400));
            var height = Ease.Mix(eye.Y, perch, up);
            var reach = Ease.Mix(away, PerchBack, Ease.Softer(Ease.Over(t, LeaveMs + 250, PerchedMs)));
            var lookY = Ease.Mix(OrbitalStrike.Height, 16, Ease.Softer(Ease.Over(t, 1100, PerchedMs + 200)));
            if (t > pulse)
            {
                var star = OrbitalStrike.PulseHeight((long)t);
                height = star + Ease.Mix(perch - OrbitalStrike.Height, ChaseGap, Ease.Soft(fall * 1.15));
                reach = Ease.Mix(PerchBack, ChaseBack, Ease.Soft(fall * 1.25));
                lookY = Ease.Mix(16, 0, Ease.Soft(fall * 2));
            }
            double x = reach * Math.Sin(bearing), z = reach * Math.Cos(bearing);
            var (yaw, pitch) = Aim(new Vector3((float)x, (float)height, (float)z), new Vector3(0, (float)lookY, 0));
            // a caster on top of the target would whip past the star: up to the fall, tilt as if from further out
            if (t <= pulse) pitch = Math.Atan2(lookY - height, Math.Max(reach, Ease.Mix(60, PerchBack, Ease.Soft(Ease.Over(t, 1900, 2900)))));
            // straight down has no turn: stop short of it
            pitch = Math.Max(pitch, -86 * Math.PI / 180);
            var gaze = Ease.Soft(Ease.Over(t, 120, 970));
            yaw = yaw0 + Math.IEEERemainder(yaw - yaw0, 2 * Math.PI) * gaze;
            pitch = Ease.Mix(pitch0, pitch, gaze);
            double lens = fov;
            lens = Ease.Mix(lens, fov * 0.92, Ease.Soft(Ease.Over(t, 200, 1100)));
            lens = Ease.Mix(lens, LanceFov, Ease.Soft(Ease.Over(t, 1200, 2400)));
            lens = Ease.Mix(lens, HushFov, Ease.Soft(Ease.Over(t, hush, hush + 420)));
            lens = Ease.Mix(lens, FallFov, Math.Pow(fall, 1.6));
            keys.Add(new CameraKey(TimeSpan.FromMilliseconds(t), new CameraPose(At(center, x, height, z), Turn(yaw, pitch)), Lens(lens)));
        }
        // it outlasts a late impact by a little, then finds its own way back
        return new CameraOverride(Path: new CameraPath(keys), Duration: TimeSpan.FromMilliseconds(impact + 900), Blend: Fade(40, 450));
    }

    private static float Lens(double fov) => (float)Math.Clamp(fov, 1, 170);
    private static CameraBlend Fade(int inMs, int outMs) => new(TimeSpan.FromMilliseconds(inMs), TimeSpan.FromMilliseconds(outMs));

    /// <summary>A view from the body that the player didn't leave: it leans in as the star falls. Null when it would not be seen.</summary>
    internal static CameraOverride? LeanIn(double metres, float fov, bool rides = false)
    {
        var k = Share(metres, rides);
        if (k < 0.05) return null;
        const int ms = OrbitalStrike.ImpactMs - OrbitalStrike.PulseMs;
        return new CameraOverride(Lens: new CameraLens(Lens(fov * (1 - 0.14 * k))),
            Shake: new CameraShake((float)(0.03 * k), 21, TimeSpan.Zero, 1451), Duration: TimeSpan.FromMilliseconds(ms + 500), Blend: Fade(ms, 300));
    }

    /// <summary>Between contact and the front's arrival (<paramref name="front"/> false), or from its arrival on. With
    /// <paramref name="hold"/> the view stays there and blends back; without it the player looks where they like.</summary>
    internal static CameraOverride? AfterShot(double metres, float fov, bool front, CameraPose? hold = null, bool rides = false)
    {
        var k = Share(metres, rides);
        if (k < 0.05) return null;
        var lens = Lens(front ? fov + FrontPush * k : fov * 0.94);
        var shake = front ? new CameraShake((float)(FrontShake * k), 9.5f, TimeSpan.FromMilliseconds(1700), 3817)
            : new CameraShake((float)(0.05 * k), 24, TimeSpan.Zero, 1451);
        return new CameraOverride(
            Path: hold == null ? null : new CameraPath([new CameraKey(TimeSpan.Zero, hold, lens)]),
            Lens: hold == null ? new CameraLens(lens) : null, Shake: shake,
            Duration: TimeSpan.FromMilliseconds(front ? 1900 : Math.Max(60, Math.Round(FrontMs(metres, rides))) + 200),
            Blend: front ? Fade(50, 1450) : null);
    }

    /// <summary>Where the view comes down after the ride: null when the player's own view (<paramref name="own"/>) already shows the
    /// blast, else that place, turned to it.</summary>
    internal static CameraPose? Landing(CameraPose own, WorldPosition center)
    {
        var (yaw, pitch) = Aim(From(center, own.Position), new Vector3(0, 20, 0));
        var to = Turn(yaw, pitch);
        return Vector3.Dot(Vector3.Transform(Vector3.UnitZ, to), Vector3.Transform(Vector3.UnitZ, own.Rotation)) > 0.82f ? null
            : own with { Rotation = to };
    }

    // -------------------------------------------------------------------------------------------------- the screen -----

    private static ScreenVignette Edge(string color, double amount, double radius, double softness) =>
        new() { Color = color, Amount = (float)amount, Radius = (float)radius, Softness = (float)softness };
    private static float S(double ms) => (float)(ms / 1000);

    // Screen effects work on the finished picture: less Exposure turns a white star grey. Gamma below 1 darkens everything but white.

    /// <summary>The light goes out of the day.</summary>
    internal static ScreenEffect Dusk(double k) => new()
    {
        Order = 0, Strength = (float)k, FadeIn = 1.5f, Seconds = S(OrbitalStrike.ImpactMs - 1500 + 500), FadeOut = 0.4f,
        Gamma = 0.54f, Contrast = 1.05f, Saturation = 0.76f, Temperature = -0.38f, Vignette = Edge("#030408", 0.6, 0.35, 0.75)
    };

    /// <summary>Everything holds its breath.</summary>
    internal static ScreenEffect Hush(double k) => new()
    {
        Order = 1, Strength = (float)k, FadeIn = 0.28f, Seconds = S(OrbitalStrike.ImpactMs - OrbitalStrike.HushMs - 280 + 500), FadeOut = 0.4f,
        Gamma = 0.62f, Contrast = 1.06f, Saturation = 0.6f, Vignette = Edge("#000000", 0.85, 0.2, 0.8)
    };

    /// <summary>The lance strikes (a flash).</summary>
    internal static ScreenEffect Spark(double k) => new()
    { Order = 2, Strength = (float)k, Seconds = 0.02f, FadeOut = 0.42f, Exposure = 0.9f };

    /// <summary>The cut at contact: a blink, or a slow dip for a player who wants no flashes.</summary>
    internal static ScreenEffect Black(bool soft) => new()
    {
        Order = 5, FadeIn = soft ? 0.3f : S(BlackBeforeMs), Seconds = S(BlackHoldMs), FadeOut = soft ? 0.5f : 0.02f,
        Fill = new ScreenColor("#000000", 1)
    };

    /// <summary>The flash.</summary>
    internal static ScreenEffect White(double k) => new()
    { Order = 6, Strength = (float)k, Seconds = 0.05f, FadeOut = 0.45f, Exposure = 1.2f, Fill = new ScreenColor("#fffaed", 0.92f) };

    /// <summary>The fireball lights everything.</summary>
    internal static ScreenEffect Glare(double k) => new()
    { Order = 3, Strength = (float)k, FadeIn = 0.02f, Seconds = 0.25f, FadeOut = 1.5f, Temperature = 0.55f, Exposure = 0.35f, Contrast = 1.05f };

    /// <summary>Eyes that looked into it: the world is dark for a while, and comes back.</summary>
    internal static ScreenEffect Dazzled(double k) => new()
    {
        Order = 4, Strength = (float)k, FadeIn = 0.9f, Seconds = 1.8f, FadeOut = 3.4f, Gamma = 0.6f, Contrast = 1.05f, Saturation = 0.92f,
        Vignette = Edge("#050301", 0.5, 0.45, 0.7)
    };

    /// <summary>The wall of dust goes through the player.</summary>
    internal static ScreenEffect Dust(double k) => new()
    { Order = 7, Strength = (float)k, FadeIn = 0.05f, Seconds = 0.05f, FadeOut = 1.3f, Fill = new ScreenColor("#6b4d33", 0.42f), Saturation = 0.7f };

    // --------------------------------------------------------------------------------------------------- the server -----

    private static OrbitalShow? _here;
    private static NetChannel? _channel;
    private static Logger? _log;
    private static uint _seq;
    private static bool _sendSaid;

    /// <summary>The players of one strike who were told that it started.</summary>
    internal sealed class Audience(uint seq, WorldPosition center, EntityId caster)
    {
        internal readonly List<EntityId> Players = [];
        internal bool Ended;
        internal void Tell(EntityId who, ShowCue cue) => Send(who, new ShowNote(seq, cue, center, who == caster));
    }

    internal static void Register(Mod mod)
    {
        _log = mod.Context.Log;
        _sendSaid = false;
        _here?.Close(true);
        _here = null;
        try { _channel?.Dispose(); }
        catch (Exception ex) { _log.Info($"more-spells: the old show channel: {ex.Message}"); }
        _channel = null;
        try
        {
            _channel = Network.Channel(Channel, "1", required: false)
                .Register<ShowNote>((m, _) => _here?.Hear(m, Environment.TickCount64), NetDirection.ToClient);
        }
        catch (Exception ex) when (ex is KilnUnavailableException or InvalidOperationException or NotSupportedException or ArgumentException)
        {
            _log.Info($"more-spells: players joined to this game see Orbital Strike without its camera and screen ({Channel}: {ex.Message})");
        }
        if (!Client.Available || !Client.IsClient) return;   // a dedicated server has no screen
        _here = new OrbitalShow(new Stagecraft(_log, () => BlinkLooks.Settings));
        Client.Tick -= Watch;
        Client.Tick += Watch;
    }

    /// <summary>Server tick: the clock starts. Tells everyone near enough to see it.</summary>
    internal static Audience Open(WorldPosition center, EntityId caster)
    {
        var all = new Audience(++_seq, center, caster);
        try
        {
            foreach (var p in Players.All)
                if (p.InGame && !p.IsDead && (p.Entity == caster || Players.PositionOf(p.Entity) is { } feet && feet.DistanceTo(center) < Far))
                    all.Players.Add(p.Entity);
        }
        catch (Exception ex) { SaySend(ex); }
        Tell(all, ShowCue.Start);
        return all;
    }

    /// <summary>Server tick: tells the same players what happened next. Off says nothing once the impact was told.</summary>
    internal static void Tell(Audience? all, ShowCue cue)
    {
        if (all == null || all.Ended) return;
        all.Ended = cue != ShowCue.Start;
        foreach (var who in all.Players) all.Tell(who, cue);
    }

    private static void Send(EntityId who, ShowNote note)
    {
        try
        {
            if (Game.IsHostPlayer(who)) Client.Post(() => _here?.Hear(note, Environment.TickCount64));   // the host's own game: same process
            else _channel?.SendTo(who, note);
        }
        catch (Exception ex) { SaySend(ex); }
    }

    private static void SaySend(Exception ex)
    {
        if (!_sendSaid) _log?.Info($"more-spells: Orbital Strike's camera and screen were not sent: {ex.Message}");
        _sendSaid = true;
    }

    // ----------------------------------------------------------------------------------------------- a player's game -----

    private readonly IStage _stage;
    private ShowNote? _note;
    private Beats? _beats;
    private long _start;
    private CameraPose? _from;       // the view the show started from
    private WorldPosition? _stood;   // where the body stood then
    private float _fov;
    private bool _riding;
    private ScreenHandle _dusk, _hush, _black;
    private SoundHandle _wind;

    internal OrbitalShow(IStage stage) => _stage = stage;

    internal bool Riding => _riding;
    internal bool Idle => _note == null;

    /// <summary>This game's camera and screen, shared with the other spells' kick (LookKick): a mod has one camera lease.</summary>
    internal static IStage? Stage => _here?._stage;
    /// <summary>A strike's show has the camera and screen now.</summary>
    internal static bool Playing => _here is { Idle: false };
    /// <summary>The view is up in the sky with a strike of this player's own.</summary>
    internal static bool InTheSky => _here is { Riding: true };

    private static void Watch(in TickInfo tick)
    {
        if (_here is not { _stage: Stagecraft stage } here) return;
        stage.Step();
        if (here.Idle) return;
        try
        {
            if (!Client.InGame) { here.Close(true); stage.Forget(); }
            else here.Step(Environment.TickCount64);
        }
        catch (Exception ex)
        {
            _log?.Info($"more-spells: Orbital Strike's camera and screen stopped: {ex.Message}");
            here.Close(false);
        }
    }

    /// <summary>Client main thread, each step while a strike is on.</summary>
    internal void Step(long now)
    {
        if (_beats is not { } beats) return;
        // a camera that was refused, or a body that teleports or falls: they need to see where they are
        if (_riding && (!_stage.Filming || _stood is { } was && _stage.Body() is { } body && body.DistanceTo(was) > StrayMetres))
        {
            _riding = false;
            _stage.Stop(_wind);
            _stage.Stop(_black);
            _stage.Release();
        }
        beats.Play(now - _start);
        if (beats.Done && _note is { Cue: ShowCue.Impact }) (_note, _beats) = (null, null);
    }

    /// <summary>Client main thread: a note from the server.</summary>
    internal void Hear(ShowNote note, long now)
    {
        switch (note.Cue)
        {
            case ShowCue.Start: Begin(note, now); break;
            case ShowCue.Impact when _note is { Cue: ShowCue.Start } n && n.Seq == note.Seq: Contact(n with { Cue = ShowCue.Impact }, now); break;
            case ShowCue.Off when _note?.Seq == note.Seq: Close(false); break;
        }
    }

    private void Begin(ShowNote note, long now)
    {
        Close(true);
        (_note, _start, _stood) = (note, now, _stage.Body());
        if (_stage.MovesCamera) (_from, _fov) = _stage.Seen();
        var k = Share(Metres(), note.Rides);
        var beats = _beats = new Beats()
            .At(0, () => _dusk = _stage.Screen(Dusk(k)))
            .At(OrbitalStrike.BeamMs, () => _stage.Screen(Spark(k), flash: true))
            .At(OrbitalStrike.HushMs, () => _hush = _stage.Screen(Hush(k)));
        if (note.Rides && _from is { } from) _riding = _stage.Shoot(Ride(from, _fov, note.Center));
        if (_riding)
        {
            _wind = _stage.Hear("orbital-ride");
            var soft = !_stage.Flashes;
            beats.At(OrbitalStrike.ImpactMs - (soft ? 300 : BlackBeforeMs), () => { if (_riding) _black = _stage.Screen(Black(soft)); });
        }
        else beats.At(OrbitalStrike.PulseMs, () => { if (_fov > 0 && LeanIn(Metres(), _fov, note.Rides) is { } lean) _stage.Shoot(lean); });
        // no word of the impact: the server is gone, or far behind
        beats.At(OrbitalStrike.ImpactMs + 12000, () => Close(false));
        beats.Play(0);
    }

    private void Contact(ShowNote note, long now)
    {
        (_note, _start) = (note, now);
        var cut = _riding && _black != ScreenHandle.None ? BlackAfterMs : 0;
        var metres = Metres();
        var k = Share(metres, note.Rides);
        var arrives = Math.Round(FrontMs(metres, note.Rides));
        CameraPose? hold = null;
        _beats = new Beats()
            .At(0, () => _stage.Hear("orbital-blow", k))   // under the dark, together with the world's own blow
            .At((int)Math.Max(cut + 60, arrives - FrontSwellMs), () => _stage.Hear("orbital-front", k))
            .At(cut, () =>
            {
                // the flash covers the cut and the end of the dark; without flashes they fade
                var sharp = _stage.Flashes;
                _stage.Screen(White(k), flash: true);
                _stage.Screen(Glare(k));
                foreach (var h in new[] { _black, _dusk, _hush }) _stage.Stop(h, sharp);
                if (_riding && (_stage.Own() ?? _from) is { } own) hold = Landing(own, note.Center);
                if (_fov > 0 && AfterShot(metres, _fov, false, hold, note.Rides) is { } shot) _stage.Shoot(shot);
                else _stage.Release();
                _riding = false;
            })
            .At(cut + 450, () => _stage.Screen(Dazzled(k)))
            .At((int)Math.Max(cut + 60, arrives), () =>
            {
                _stage.Screen(Dust(Share(metres)), flash: true);   // the dust itself only where it comes, whoever cast it
                if (_fov > 0 && AfterShot(metres, _fov, true, hold, note.Rides) is { } shot) _stage.Shoot(shot);
            });
        _beats.Play(0);
    }

    private void Close(bool immediate)
    {
        (_note, _beats, _from, _fov, _riding) = (null, null, null, 0, false);
        (_dusk, _hush, _black, _wind) = (default, default, default, default);
        _stage.Drop(immediate);
    }

    private double Metres() => _note is not { } note ? double.PositiveInfinity
        : (_stage.Body() ?? _from?.Position)?.DistanceTo(note.Center) ?? Near;
}
