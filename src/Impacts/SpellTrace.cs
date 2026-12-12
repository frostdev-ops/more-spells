using System.Diagnostics;
using System.Numerics;
using Kiln;

namespace MoreSpells;

// Playtest trace (owner 12-11: "projectiles sometimes don't show up", "spells aren't hitting where I aim"). Kiln logs no projectile spawns,
// so this writes one line per player's staff cast (where the caster stood, where the camera aimed, the direction the release took) and one
// per impact (what it hit, where, how far from the caster, how long after the cast). Every player's spell is traced, the game's own too, so
// a More Spells cast can be compared with a vanilla one: SpellName is the name the game shows ("Ray of Frost"), not the block key, so a
// "more-spells." prefix filter matched nothing (the first playtest's trace stayed empty). A cast whose impact comes a frame later a few metres
// away was too fast to see; a cast with no impact at all, or one landing off the aim line, is a bug to report. Capped so a long session
// can't flood the log. Turn Enabled off before release.
internal static class SpellTrace
{
    private static readonly bool Enabled = false;
    private const int MaxLines = 1500;

    private static readonly List<IDisposable> Subscriptions = new();
    private static readonly Dictionary<(ulong Caster, uint Spell), (long At, Vector3 From)> LastCast = new();
    private static readonly Stopwatch Clock = Stopwatch.StartNew();
    private static Logger? _log;
    private static int _lines;

    public static void Register(Mod mod)
    {
        if (!Enabled) return;
        _log = mod.Context.Log;
        foreach (var s in Subscriptions) s.Dispose();
        Subscriptions.Clear();
        _lines = 0;
        mod.Context.Scheduler.Post(() =>
        {
            try
            {
                // last of all handlers, so the line shows what the release really does after every other handler had its say
                Subscriptions.Add(SpellEvents.OnCast(OnCast, int.MinValue));
                Subscriptions.Add(SpellEvents.OnImpact(OnImpact, int.MinValue));
                _log?.Info("more-spells: spell trace on (one line per player's spell cast and impact, for the playtest)");
            }
            catch (Exception ex) when (ex is KilnUnavailableException or InvalidOperationException)
            {
                _log?.Warn($"more-spells: spell trace unavailable here: {ex.Message}");
            }
        });
    }

    private static bool Budget() => _lines < MaxLines && ++_lines > 0;

    private static string Fmt(Vector3 v) => $"({v.X:0.0}, {v.Y:0.0}, {v.Z:0.0})";
    private static Vector3 V(WorldPosition p) => new((float)p.X, (float)p.Y, (float)p.Z);

    private static void OnCast(ref SpellCastEvent e)
    {
        if (e.IsNpc || !Budget()) return;
        var from = World.Position(e.Caster) is { } p ? V(p) : Vector3.Zero;
        lock (LastCast) LastCast[(e.Caster.Value, e.Spell.Value)] = (Clock.ElapsedMilliseconds, from);
        var aim = e.Aim;
        var dir = e.Direction is { } d ? Fmt(d) : "game's own";
        var aimText = aim is null ? "no aim" : $"camera {Fmt(V(aim.Origin))} looking {Fmt(aim.Direction)}";
        _log?.Info($"more-spells trace: cast {e.SpellName} [{e.Kind}] by {e.Caster} at {Fmt(from)}; count {e.Count}, spread {e.Spread:0.#}, " +
                   $"direction {dir}; {aimText}");
    }

    private static void OnImpact(ref SpellImpactEvent e)
    {
        if (e.IsNpc || e.IsRepeat || !Budget()) return;
        var at = V(e.Position);
        string since = "no cast seen";
        string dist = "?";
        lock (LastCast)
            if (LastCast.TryGetValue((e.Caster.Value, e.Spell.Value), out var c))
            {
                since = $"{Clock.ElapsedMilliseconds - c.At} ms after the cast";
                dist = $"{Vector3.Distance(c.From, at):0.0} m";
            }
        _log?.Info($"more-spells trace: impact {e.SpellName} [{e.Kind}] on {e.Target}{(e.IsWeakSpot ? " (weak spot)" : "")} at {Fmt(at)}, " +
                   $"{dist} from the caster, {since}");
    }
}
