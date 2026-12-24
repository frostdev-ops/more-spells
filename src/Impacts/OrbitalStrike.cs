// SPDX-License-Identifier: MIT
using Kiln;

namespace MoreSpells;

/// <summary>One fixed point for the entire sequence. The server owns the clock, permissions,
/// terrain jobs, damage, particles and positional sounds. What it does to a player's view and screen is OrbitalShow's.</summary>
public sealed class OrbitalStrike
{
    internal const string Name = "orbital-strike";
    /// <summary>Reach: along the caster's view (LongAim). Its effects are drawn in full up to 420 m from the camera ("cullDistance").</summary>
    internal const float Height = 110, Reach = 400, BlastRadius = 35;
    /// <summary>The beats: the eclipse opens, the lance strikes, everything holds still, the star falls, it lands.</summary>
    internal const int GateMs = 250, BeamMs = 2500, HushMs = 3850, PulseMs = 4250, ImpactMs = 5800;
    /// <summary>How far its effects are sent: the caster has to get them at the full reach.</summary>
    internal const float RelayRange = Reach + 120;
    /// <summary>How long a far target may take to load before the caster is told.</summary>
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(8);
    /// <summary>How far its sounds carry: the largest distance of each cue in assets/cook.json. A server has no cooked cues to read it from.</summary>
    internal const float SoundRange = 700, StoneRange = 170;
    /// <summary>The sounds of the sky come from this high over the target, so the caster hears them equally well from the ground and from
    /// the view on its perch.</summary>
    internal const double SkySound = 74;
    private const int RecoveryMs = 16000;
    private readonly Logger _log;
    private readonly Scheduler _scheduler;
    private readonly HashSet<EntityId> _giving = [];
    private long _ready;
    private Strike? _active;
    private readonly Search _search = new();
    private bool _warned;

    private sealed class Request(EntityId who) : KilnEvent
    {
        public EntityId Who { get; } = who;
    }

    /// <summary>The one search for a target there can be. It may wait seconds for far land, and is over at once when its caster leaves or
    /// the world stops: it must neither hold the sky for the others nor strike in the next world.</summary>
    internal sealed class Search
    {
        private EntityId _who;
        private object? _mine;

        internal bool Busy => _mine != null;
        internal object Begin(EntityId who)
        {
            _who = who;
            return _mine = new object();
        }
        internal bool Runs(object mine) => _mine == mine;
        internal void End(object mine) { if (_mine == mine) _mine = null; }
        internal void Left(EntityId who) { if (_who == who) _mine = null; }
        internal void Clear() => _mine = null;
    }

    private sealed class Strike(EntityId caster, WorldPosition center)
    {
        public readonly EntityId Caster = caster;
        public readonly WorldPosition Center = center;
        public readonly List<VfxHandle> Windup = [];
        public readonly List<SoundHandle> Charging = [];
        public OrbitalShow.Audience? Audience;
        public BuildJob? Job;
    }

    private OrbitalStrike(Mod mod) => (_log, _scheduler) = (mod.Context.Log, mod.Context.Scheduler);

    internal static void Register(Mod mod)
    {
        var spell = new OrbitalStrike(mod);
        Events.On<Request>(e => spell.Begin(e.Who));
        Events.On<PlayerLeftEvent>(e =>
        {
            if (spell._active is { } strike && strike.Caster == e.Player.Entity) spell.Abort(strike);
            spell._search.Left(e.Player.Entity);
            spell._giving.Remove(e.Player.Entity);
        });
        Events.On<ServerStoppingEvent>(_ =>
        {
            if (spell._active is { } strike) spell.Abort(strike);
            spell._search.Clear();
            spell._giving.Clear();
            spell._ready = 0;
        });
        try
        {
            Commands.Register("orbital", spell.Give, CommandPermission.Everyone,
                description: "In creative mode, take one Orbital Strike for your staff. Removes terrain.");
        }
        catch (InvalidOperationException ex) { spell._log.Warn($"Orbital Strike command unavailable: {ex.Message}"); }
    }

    // An Impact native can run on a worker. Creative.IsOn, player aim and all changes belong on the server tick.
    [ImpactNative("OrbitalStrike")]
    public static bool Release(EntityId caster)
    {
        if (caster.IsNone) return false;
        Events.Enqueue(new Request(caster));
        return true;
    }

    private static bool Allowed(EntityId who) =>
        Players.Available && Players.Find(who) is { InGame: true, IsDead: false } && Creative.IsOn(who);

    // Each line in the caster's language (src/Texts.cs): a key of i18n/en.json, or a ChatLine (a key and an error's own words).
    private static void Tell(EntityId who, string key, params object?[] args) => Say(who, language => Texts.Get(language, key, args));
    private static void Tell(EntityId who, ChatLine line) => Say(who, line.In);

    private static void Say(EntityId who, Func<string, string> text)
    {
        if (!Chat.Available || !Players.Available || !Players.IsPlayer(who)) return;
        var language = Texts.LanguageOf(who);
        Chat.Tell(who, $"{Texts.SpellName(language, Name, "Orbital Strike")} • {text(language)}");
    }

    // A separate command keeps the item out of loot, recipe discovery and /spells tiers.
    private void Give(CommandContext c)
    {
        var language = c.Source.IsPlayer ? Texts.LanguageOf(c.Source.Player) : Texts.En;
        if (!c.Source.IsPlayer || !Allowed(c.Source.Player))
        {
            c.Reply(Texts.Get(language, "orbital/creative-only"));
            return;
        }
        var who = c.Source.Player;
        if (!Items.Available || Blocks.Find(Name, "more-spells") is not SpellHandle item ||
            Items.Read(who) is not { Initialized: true } bag)
        {
            c.Reply(Texts.Get(language, "orbital/loading"));
            return;
        }
        if (bag.Slots.Any(s => s.Item.Value == item.Id && s.Count > 0) || !_giving.Add(who))
        {
            c.Reply(Texts.Get(language, "orbital/have"));
            return;
        }
        _ = GiveOne(who, new ItemId(item.Id));
    }

    private async Task GiveOne(EntityId who, ItemId id)
    {
        try
        {
            var result = await Items.Give(who, id);
            if (result.Ok) Tell(who, "orbital/given");
            else Say(who, _ => result.Message);   // Kiln's own words
        }
        catch (Exception e) { Say(who, _ => e.Message); }
        finally { _giving.Remove(who); }
    }

    private void Begin(EntityId who)
    {
        if (!Allowed(who)) { Tell(who, "orbital/creative"); return; }
        if (_active != null || _search.Busy || Environment.TickCount64 < _ready)
        {
            Tell(who, "orbital/clearing");
            return;
        }
        _ = Lock(who, _search.Begin(who));
    }

    // The target is where the caster looks at the release. Near them all of this happens in one step; far out the land has to load first.
    private async Task Lock(EntityId who, object search)
    {
        bool Wanted() => _search.Runs(search) && Allowed(who);
        try
        {
            if (LongAim.ViewOf(who) is not { } view) { Tell(who, "orbital/aim", (int)Reach); return; }
            var (what, point) = await LongAim.Find(view.Start, view.Direction, Reach, _scheduler, Patience, Wanted);
            if (!Wanted()) return;
            if (what != LongAim.Found.Ground)
            {
                if (what == LongAim.Found.Nothing) Tell(who, "orbital/aim", (int)Reach);
                else Tell(who, "orbital/ground");
                return;
            }
            // the whole crater, before its ground is looked at: a target at the edge of the loaded land has half of it missing
            await OrbitalCrater.Load(point, Patience);
            var ground = await GroundUnder(Above(point, 2), 7);
            // the face of a cliff: the view stopped just outside it, with nothing under that. Step into it, and go up from there.
            if (ground is { Ok: true, Hit: null }) ground = await GroundUnder(Above(LongAim.Along(point, view.Direction, 0.75), 2), 7);
            if (!Wanted()) return;
            if (!ground.Ok || ground.Hit is not { } hit)
            {
                Tell(who, "orbital/ground");
                return;
            }
            var center = await OnTop(hit.Position);
            if (!Wanted()) return;
            if (!OrbitalCrater.CanCarve(who, center, out var reason)) { Tell(who, reason); return; }
            _active = new Strike(who, center);
            _ = Run(_active);
        }
        catch (OperationCanceledException) { }
        catch (Exception e) { if (_search.Runs(search)) Tell(who, "orbital/lock-failed", e.Message); }
        finally { _search.End(search); }
    }

    // A ray's own memory of the land follows some steps after the land has loaded.
    private async Task<VoxelRayResult> GroundUnder(WorldPosition from, double down)
    {
        long until = Environment.TickCount64 + 1500;
        while (true)
        {
            var ground = Queries.GroundBelow(from, down);
            if (ground.Ok || Environment.TickCount64 >= until) return ground;
            await _scheduler.NextTick();
        }
    }

    // The strike comes down from the sky, so on a slope or a cliff it lands on top. Anything else over the target is Run's to refuse.
    private async Task<WorldPosition> OnTop(WorldPosition center)
    {
        var at = center;
        for (var i = 0; i < 4; i++)
        {
            var column = OrbitalCrater.SkyColumn(Build.BoxBetween(Above(at, 1), Above(at, Height)));
            if (column.IsEmpty || !await Build.Load(column, TimeSpan.FromSeconds(3)) || !Build.TryRead(column, out var over)) break;
            var up = LongAim.Climb(over);
            if (up == 0) break;
            if (at.Y + up - center.Y > LongAim.MostClimb) return center;
            if (GroundRim.Surface(await GroundUnder(Above(at, up + 1), 4)) is not { } top || top.Y <= at.Y) break;
            at = top;
        }
        if (at != center) await OrbitalCrater.Load(at, Patience);
        return at;
    }

    /// <summary>What the impact leaves in the world: when after it, and how high over the target.</summary>
    internal static readonly (int Ms, string Name, double Up)[] Blast =
        [(0, "detonation", 0.8), (0, "ejecta", 0.8), (0, "aftershock", 0.8), (120, "sky", Height), (420, "crown", 0.8), (1000, "embers", 0)];

    internal static WorldPosition Above(WorldPosition at, double height) => at with { Y = at.Y + height };

    /// <summary>How high over the target the star is: the curve of fall() in shaders/orbital-star.hlsl.</summary>
    internal static double PulseHeight(long elapsedMs)
    {
        var u = Ease.Over(elapsedMs, PulseMs, ImpactMs);
        return Height * (1 - u * u * (0.55 + 0.45 * u));
    }

    internal static WorldPosition PulseAt(WorldPosition target, long elapsedMs) => Above(target, PulseHeight(elapsedMs));

    private VfxHandle Play(string name, WorldPosition at, Strike? windup = null)
    {
        try
        {
            if (!Vfx.Available) return default;
            var h = Vfx.PlayAt(VfxId.Named("more-spells", name), at,
                lifetime: windup == null ? null : TimeSpan.FromMilliseconds(ImpactMs + 500), radius: RelayRange);
            if (!h.IsNone) windup?.Windup.Add(h);
            return h;
        }
        catch (Exception e) { Warn(e); return default; }
    }

    private void Warn(Exception e)
    {
        if (!_warned) _log.Warn($"Orbital Strike presentation unavailable: {e.Message}");
        _warned = true;
    }

    private void Stop(VfxHandle handle, bool immediate)
    {
        try { if (!handle.IsNone) Vfx.Stop(handle, immediate: immediate); }
        catch (Exception e) { Warn(e); }
    }

    private void Abort(Strike s)
    {
        if (_active != s) return;
        _active = null;
        s.Job?.Cancel();
        foreach (var handle in s.Windup) Stop(handle, true);
        s.Windup.Clear();
        Quiet(s, 75);
        OrbitalShow.Tell(s.Audience, ShowCue.Off);   // nothing once the impact was told
    }

    private void Quiet(Strike s, int fadeMs)
    {
        foreach (var h in s.Charging)
        {
            try { Sound.Stop(h, TimeSpan.FromMilliseconds(fadeMs)); }
            catch (Exception e) { Warn(e); }
        }
        s.Charging.Clear();
    }

    // Each cue starts at its server beat. A canceled cast never gets as far as the blast mix.
    private void Cue(string name, WorldPosition at, Strike? windup = null, float range = SoundRange)
    {
        try
        {
            if (!Sound.Available) return;
            var h = Sound.PlayAt(SoundId.Named("more-spells", "orbital-" + name), at, radius: range);
            if (!h.IsNone) windup?.Charging.Add(h);
        }
        catch (Exception e) { Warn(e); }
    }

    private void Beam(Strike s)
    {
        Play("orbital-column", s.Center, s);
        Play("orbital-scorch", Above(s.Center, 0.3), s);
        Cue("fire", Above(s.Center, SkySound), s);
        Cue("lance", Above(s.Center, SkySound), s);
    }

    // What its two hits (blocks/orbital-strike.json) do to crates, doors and furniture: hardly anything is left standing.
    internal static readonly PropArea IgnitionOnThings = new() { Spell = Name, Radius = 6, Each = new(100, 100, 100) };
    internal static readonly PropArea BlastOnThings = new() { Spell = Name, Radius = 35, Each = new(500, 500, 500), Most = 160 };

    private async Task Contact(Strike s, bool final)
    {
        try
        {
            var at = Above(s.Center, 0.8);
            var template = final ? "more-spells.orbital-blast.delivery" : "more-spells.orbital-ignition.delivery";
            // Use the original surface before excavation. The zone does its own enemy filter.
            var hit = await Abilities.RunImpact(template, at, new ImpactOptions { Root = s.Caster, Tag = "more-spells" });
            if (hit.IsNone) _log.Warn($"Orbital Strike could not start {template}");
            PropBreaking.Blast(final ? BlastOnThings : IgnitionOnThings, s.Caster, at);
        }
        catch (Exception e) { _log.Warn($"Orbital Strike contact failed: {e.Message}"); }
    }

    private const int SlopeCells = 4;

    internal static string? SkyRefusal(CellBox column, Voxel[]? sky)
    {
        if (column.IsEmpty || sky == null || sky.LongLength != column.Count)
            return "orbital/sky-loading";
        // Unpainted building blocks can have zero fill and report IsAir. Right over the target, thinly filled terrain is the slope's own surface.
        return sky.Where((v, i) => v.IsBuilding || !v.IsAir && (i >= SlopeCells || v.Fill >= 128)).Any() ? "orbital/sky-blocked" : null;
    }

    // Match the seventeen fans of ejecta in orbital.hlsl. The returns are cosmetic.
    // Project one per step, onto the terrain that exists after the blast.
    internal const int Fans = 17;
    internal static (int Ms, WorldPosition Position) ReturnAt(WorldPosition at, int i)
    {
        double angle = i * 2.399963 + 0.22, reach = 32 + 35 * ((i * 0.381966 + 0.27) % 1);
        return (4650 + 200 * i, at with { X = at.X + reach * Math.Cos(angle), Z = at.Z + reach * Math.Sin(angle) });
    }

    private void ReturnDust(WorldPosition point)
    {
        try
        {
            if (!Capabilities.Is("queries.ground")) return;
            if (GroundRim.Surface(Queries.GroundBelow(Above(point, 10), 20)) is not { } floor) return;
            Play("orbital-rockfall", floor);
            Cue("stone", floor, range: StoneRange);
        }
        catch (Exception e) { Warn(e); }
    }

    private async Task Run(Strike s)
    {
        var at = Above(s.Center, 0.8);
        var beam = false;
        var descending = false;
        long nextLight = PulseMs;
        var exploded = false;
        long impactAt = 0;
        int returned = 0;
        VfxHandle light = default;
        // the terrain job decides when the impact is; the rest of it follows from there
        var opening = new Beats().At(GateMs, () =>
        {
            Play("orbital-gate", Above(s.Center, Height), s);
            Cue("focus", Above(s.Center, SkySound), s);
        });
        var after = new Beats().At(0, () => { Cue("break", at); Cue("rolling", Above(s.Center, 6)); });
        foreach (var (ms, name, up) in Blast) after.At(ms, () => Play("orbital-" + name, Above(s.Center, up)));
        try
        {
            // Long collision rays can report NotLoaded even with a loaded tile. Read the actual
            // voxel column (at most 219 cells) before starting the clock or any effects.
            var bottom = Above(s.Center, 1);
            var top = Above(s.Center, Height);
            var column = OrbitalCrater.SkyColumn(Build.BoxBetween(bottom, top));
            var loaded = await Build.Load(column, TimeSpan.FromSeconds(3));
            if (_active != s || !Allowed(s.Caster)) return;
            // A failed TryRead still supplies an array padded with air for missing cells.
            if (SkyRefusal(column, loaded && Build.TryRead(column, out var sky) ? sky : null) is { } refusal)
            {
                Tell(s.Caster, refusal);
                return;
            }
            var start = Environment.TickCount64;
            _ready = start + RecoveryMs;
            s.Audience = OrbitalShow.Open(s.Center, s.Caster);
            Play("orbital-target", Above(s.Center, 0.15), windup: s);
            using var rim = GroundRim.Orbital(s.Center, TimeSpan.FromMilliseconds(ImpactMs));
            long keep = 0;
            while (_active == s)
            {
                await _scheduler.NextTick();
                if (_active != s || !Allowed(s.Caster)) return;
                long elapsed = Environment.TickCount64 - start;
                if (elapsed >= keep)
                {
                    // far from every player the server lets go of the land; asking for it keeps it, or brings it back in time
                    keep = elapsed + 500;
                    OrbitalCrater.KeepLoaded(s.Center);
                    // the last rocks land outside the crater
                    for (var i = returned; i < Fans && Build.Grid != null; i++)
                    {
                        var rock = ReturnAt(s.Center, i).Position;
                        Build.IsLoaded(Build.BoxBetween(Above(rock, -10), Above(rock, 10)));
                    }
                }
                if (s.Job is { } job)
                {
                    if (job.Completed.IsCompleted)
                    {
                        var result = await job.Completed;
                        s.Job = null;
                        if (!result.Succeeded)
                        {
                            Tell(s.Caster, "orbital/edit-stopped", result.Reason);
                            _log.Warn($"Orbital Strike job failed: {result.Reason}, rollback complete: {result.RollbackComplete}");
                            return;
                        }
                        _log.Info($"Orbital Strike {(exploded ? "crater" : "sear")} changed {job.Progress.CellsChanged} cells at {s.Center}");
                    }
                    else if (elapsed > (exploded ? 18000 : ImpactMs))
                    {
                        Tell(s.Caster, "orbital/ground-slow");
                        return;
                    }
                }
                opening.Play(elapsed);
                if (!beam && elapsed >= BeamMs)
                {
                    if (!OrbitalCrater.TryStart(s.Caster, s.Center, false, out s.Job, out var reason))
                    { Tell(s.Caster, reason); return; }
                    beam = true;
                    Beam(s);
                    _ = Contact(s, false);
                }
                if (elapsed >= PulseMs && elapsed < ImpactMs)
                {
                    var point = PulseAt(s.Center, elapsed);
                    if (!descending)
                    {
                        descending = true;
                        // The star falls on the GPU (orbital-star.hlsl, the same curve as PulseHeight). Only its
                        // small pool of moving light needs positions from here.
                        Play("orbital-pulse", s.Center, s);
                        light = Play("orbital-wake", point, s);
                        Cue("fall", Above(s.Center, SkySound), s);
                    }
                    if (!light.IsNone && elapsed >= nextLight)
                    {
                        nextLight = elapsed + 50;
                        try { Vfx.Move(light, point); }
                        catch (Exception e) { Warn(e); light = default; }
                    }
                }
                // The dark before contact is silent, also for a sound that started late.
                if (!exploded && elapsed >= ImpactMs - OrbitalShow.BlackBeforeMs) Quiet(s, 20);
                if (!exploded && elapsed >= ImpactMs && s.Job == null)
                {
                    if (!OrbitalCrater.TryStart(s.Caster, s.Center, true, out s.Job, out var reason))
                    { Tell(s.Caster, reason); return; }
                    exploded = true;
                    impactAt = elapsed;
                    Stop(light, true);
                    s.Windup.Clear(); // all remaining emitters are finite
                    s.Charging.Clear();
                    OrbitalShow.Tell(s.Audience, ShowCue.Impact);
                    _ = Contact(s, true);
                }
                if (!exploded) continue;
                long sinceImpact = elapsed - impactAt;
                after.Play(sinceImpact);
                if (returned < Fans)
                {
                    var landing = ReturnAt(s.Center, returned);
                    if (sinceImpact >= landing.Ms)
                    {
                        if (sinceImpact - landing.Ms <= 250) ReturnDust(landing.Position);
                        ++returned;
                    }
                }
                if (returned == Fans && s.Job == null) return;
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception e)
        {
            _log.Warn($"Orbital Strike stopped: {e.Message}");
            Tell(s.Caster, "orbital/failed");
        }
        finally { Abort(s); }
    }
}
