// SPDX-License-Identifier: MIT
// The score tools/vfx-preview films: Orbital Strike as the code plays it, written down through the tests' recording stage. The server's
// side (which effect starts when) comes from OrbitalStrike's numbers, the players' side (camera, screen) from OrbitalShow itself.
#nullable enable annotations
using System.Numerics;
using System.Text.Json;
using Kiln;
using MoreSpells;

internal static class OrbitalScore
{
    private const int Frame = 16;
    private static readonly WorldPosition Center = default;

    internal static void Write(string path) => File.WriteAllText(path, JsonSerializer.Serialize(new
    {
        seconds = 15,
        centre = new[] { 0, 0, 0 },
        dig = new { sear = S(OrbitalStrike.BeamMs) + 0.1, searRadius = 6, searDepth = 3, crater = S(OrbitalStrike.ImpactMs) + 0.35, radius = 20, depth = 10 },
        plays = Plays(),
        views = new Dictionary<string, object>
        {
            ["caster"] = View(0, -75, rides: true), ["plain"] = View(0, -75, rides: false), ["bystander"] = View(62, 40, rides: false),
            ["away"] = View(0, -75, rides: true, turnedAway: true), ["calm"] = View(0, -75, rides: true, flashes: false)
        }
    }));

    private static double S(double ms) => ms / 1000;
    private static double[] P(WorldPosition p) => [p.X, p.Y, p.Z];

    private static List<object> Plays()
    {
        double impact = S(OrbitalStrike.ImpactMs);
        object Play(string name, double at, double up, double? cut = null) => new { vfx = "orbital-" + name, at, pos = new[] { 0, up, 0 }, cut };
        List<object> plays =
        [
            Play("target", 0, 0.15, impact), Play("gate", S(OrbitalStrike.GateMs), OrbitalStrike.Height),
            Play("column", S(OrbitalStrike.BeamMs), 0), Play("scorch", S(OrbitalStrike.BeamMs), 0.3), Play("pulse", S(OrbitalStrike.PulseMs), 0),
            new
            {
                vfx = "orbital-wake", at = S(OrbitalStrike.PulseMs), pos = new[] { 0, OrbitalStrike.Height, 0 }, cut = impact,
                path = Enumerable.Range(0, (OrbitalStrike.ImpactMs - OrbitalStrike.PulseMs) / 50 + 1).Select(i => OrbitalStrike.PulseMs + 50 * i)
                    .Select(ms => new[] { S(ms), 0, OrbitalStrike.PulseHeight(ms), 0 })
            }
        ];
        plays.AddRange(OrbitalStrike.Blast.Select(b => Play(b.Name, impact + S(b.Ms), b.Up)));
        plays.AddRange(Enumerable.Range(0, OrbitalStrike.Fans).Select(i => OrbitalStrike.ReturnAt(Center, i))
            .Select(r => (object)new { vfx = "orbital-rockfall", at = impact + S(r.Ms), pos = P(r.Position) }));
        return plays;
    }

    /// <summary>A player at (x, z) with the camera 4.6 m behind them, looking at the target.</summary>
    private static object View(double x, double z, bool rides, bool turnedAway = false, bool flashes = true)
    {
        const float fov = 60;
        double d = Math.Sqrt(x * x + z * z), k = (d + 4.6) / d;
        var eye = new WorldPosition(x * k + 0.6 * z / d, 3, z * k - 0.6 * x / d);
        var (yaw, pitch) = OrbitalShow.Aim(eye.ToVector3(), new Vector3(0, 20, 0));
        var own = new CameraPose(eye, OrbitalShow.Turn(yaw + (turnedAway ? 2.4 : 0), pitch));
        var stage = new RecordingStage(new CameraPose(eye, OrbitalShow.Turn(yaw, pitch - 0.12)), fov, new WorldPosition(x, 0, z)) { Natural = own, Flashes = flashes };
        var show = new OrbitalShow(stage);
        var told = false;
        show.Hear(new ShowNote(1, ShowCue.Start, Center, rides), 0);
        for (long now = 0; now < 16000; now += Frame)
        {
            stage.Now = now;
            if (!told && now >= OrbitalStrike.ImpactMs) { told = true; show.Hear(new ShowNote(1, ShowCue.Impact, Center, rides), now); }
            show.Step(now);
        }
        var q = own.Rotation;
        return new
        {
            eye = P(eye), turn = new[] { q.X, q.Y, q.Z, q.W }, person = new[] { x, z, Math.Atan2(-x, -z) }, fov,
            camera = stage.Shots.Select((s, i) => new
            {
                at = s.At, op = s.Shot == null ? "end" : i == 0 || stage.Shots[i - 1] is not (var from, { } last) || from + last.Duration.TotalMilliseconds <= s.At ? "set" : "update",
                request = s.Shot == null ? null : Request(s.Shot)
            }),
            screen = stage.Screens.Select(s => new { at = s.At, stop = s.Stopped, immediate = s.Immediate, effect = Effect(s.Effect) }),
            sounds = stage.Sounds.Select(s => new { at = s.At, cue = s.Cue, volume = s.Volume })
        };
    }

    private static object Request(CameraOverride r) => new
    {
        path = r.Path?.Keys.Select(k => new
        {
            at = k.At.TotalMilliseconds, pos = P(k.Pose.Position),
            rot = new[] { k.Pose.Rotation.X, k.Pose.Rotation.Y, k.Pose.Rotation.Z, k.Pose.Rotation.W }, fov = k.FieldOfViewDegrees
        }),
        lens = r.Lens?.FieldOfViewDegrees, duration = r.Duration.TotalMilliseconds,
        blendIn = r.Blend?.In.TotalMilliseconds ?? 0, blendOut = r.Blend?.Out.TotalMilliseconds ?? 0,
        shake = r.Shake is { } s ? new { metres = s.AmplitudeMetres, hz = s.FrequencyHz, falloff = s.Falloff.TotalMilliseconds, seed = s.Seed } : null
    };

    private static float[]? Colour(string? hex, float amount)
    {
        if (hex == null || !ScreenColor.TryParse(hex, out var c)) return null;
        return [c.R, c.G, c.B, amount];
    }

    private static Dictionary<string, object> Effect(ScreenEffect e) => new Dictionary<string, object?>
    {
        ["order"] = e.Order, ["strength"] = e.Strength, ["fadeIn"] = e.FadeIn, ["seconds"] = e.Seconds, ["fadeOut"] = e.FadeOut, ["exposure"] = e.Exposure,
        ["contrast"] = e.Contrast, ["saturation"] = e.Saturation, ["gamma"] = e.Gamma, ["temperature"] = e.Temperature,
        ["fill"] = Colour(e.Fill?.Color, e.Fill?.Amount ?? 0), ["vignette"] = Colour(e.Vignette?.Color, e.Vignette?.Amount ?? 0),
        ["vignetteRadius"] = e.Vignette?.Radius, ["vignetteSoftness"] = e.Vignette?.Softness
    }.Where(f => f.Value != null).ToDictionary(f => f.Key, f => f.Value!);
}
