// SPDX-License-Identifier: MIT
using Kiln;

namespace MoreSpells;

/// <summary>One fixed point for the entire sequence. The server owns the clock, permissions,
/// terrain jobs and damage. The camera is read once, before the first light appears.</summary>
public sealed class OrbitalStrike
{
    internal const string Name = "orbital-strike";
    internal const float Height = 110, Reach = 100, BlastRadius = 35;
    internal const int BeamMs = 2250, PulseMs = 4350, ImpactMs = 6900;
    private const float RelayRange = 220;
    private const int RecoveryMs = 16000;
    private readonly Logger _log;
    private readonly Scheduler _scheduler;
    private readonly HashSet<EntityId> _giving = [];
    private long _ready;
    private Strike? _active;
    private bool _warned;

    private sealed class Request(EntityId who) : KilnEvent
    {
        public EntityId Who { get; } = who;
    }

    private sealed class Strike(EntityId caster, WorldPosition center)
    {
        public readonly EntityId Caster = caster;
        public readonly WorldPosition Center = center;
        public readonly List<VfxHandle> Windup = [];
        public readonly List<SoundHandle> Charging = [];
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
            spell._giving.Remove(e.Player.Entity);
        });
        Events.On<ServerStoppingEvent>(_ =>
        {
            if (spell._active is { } strike) spell.Abort(strike);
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
        if (_active != null || Environment.TickCount64 < _ready)
        {
            Tell(who, "orbital/clearing");
            return;
        }
        try
        {
            if (GroundAim.At(who, Reach) is not { OnGround: true } aim || aim.Distance > Reach + 0.5)
            {
                Tell(who, "orbital/aim");
                return;
            }
            var ground = Queries.GroundBelow(Above(aim.Position, 2), 7);
            if (!ground.Ok || ground.Hit is not { } hit)
            {
                Tell(who, "orbital/ground");
                return;
            }
            var center = hit.Position;
            if (!OrbitalCrater.CanCarve(who, center, out var reason)) { Tell(who, reason); return; }
            _active = new Strike(who, center);
            _ = Run(_active);
        }
        catch (Exception e) { Tell(who, "orbital/lock-failed", e.Message); }
    }

    internal static WorldPosition Above(WorldPosition at, double height) => at with { Y = at.Y + height };

    internal static WorldPosition PulseAt(WorldPosition target, long elapsedMs)
    {
        var u = Math.Clamp((elapsedMs - PulseMs) / (double)(ImpactMs - PulseMs), 0, 1);
        return Above(target, Height * (1 - u * (0.32 + 0.68 * u)));
    }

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
        foreach (var h in s.Charging)
        {
            try { Sound.Stop(h, TimeSpan.FromMilliseconds(75)); }
            catch (Exception e) { Warn(e); }
        }
        s.Charging.Clear();
    }

    // Each cue starts at its server beat. A canceled cast never gets as far as the blast mix.
    private void Cue(string name, WorldPosition at, Strike? windup = null)
    {
        try
        {
            if (!Sound.Available) return;
            var h = Sound.PlayAt(SoundId.Named("more-spells", "orbital-" + name), at, radius: RelayRange);
            if (!h.IsNone) windup?.Charging.Add(h);
        }
        catch (Exception e) { Warn(e); }
    }

    // Visual displacement only. It never steers the camera or interrupts a normal-priority lease.
    internal static CameraOverride? Tremor(double metres, bool impact)
    {
        if (!double.IsFinite(metres) || metres < 0 || metres >= 145) return null;
        double u = Math.Clamp((metres - 22) / 123, 0, 1);
        var strength = (float)(1 - u * u * (3 - 2 * u));
        var duration = TimeSpan.FromMilliseconds(impact ? 1120 : 360);
        return new CameraOverride(Shake: new CameraShake((impact ? 0.19f : 0.048f) * strength,
            impact ? 8.5f : 15, TimeSpan.FromMilliseconds(impact ? 960 : 300), impact ? 3817u : 1451u),
            Duration: duration, Priority: -100);
    }

    private void Shake(WorldPosition center, bool impact)
    {
        try
        {
            foreach (var p in Players.All)
                if (p.InGame && !p.IsDead && Players.PositionOf(p.Entity) is { } feet &&
                    Tremor(feet.DistanceTo(center), impact) is { } request)
                    _ = ShakeOne(p.Entity, request);
        }
        catch (Exception e) { Warn(e); }
    }

    private async Task ShakeOne(EntityId player, CameraOverride request)
    {
        try
        {
            var result = await Camera.Set(player, request);
            if (!result.Ok && result.ReasonCode is not (CameraReason.Busy or CameraReason.AlreadyOwned))
                _log.Info($"Orbital Strike camera shake skipped for {player} ({result.ReasonCode}).");
        }
        catch (Exception e) { Warn(e); }
    }

    private void Beam(Strike s)
    {
        Play("orbital-column", s.Center, s);
        Play("orbital-current", Above(s.Center, Height / 2), s);
        Play("orbital-scorch", Above(s.Center, 0.3), s);
        Cue("fire", Above(s.Center, 8), s);
        Cue("lance", Above(s.Center, 31), s);
        Shake(s.Center, false);
    }

    private async Task Contact(Strike s, bool final)
    {
        try
        {
            var at = Above(s.Center, 0.8);
            var template = final ? "more-spells.orbital-blast.delivery" : "more-spells.orbital-ignition.delivery";
            // Use the original surface before excavation. The zone does its own enemy filter.
            var hit = await Abilities.RunImpact(template, at, new ImpactOptions { Root = s.Caster, Tag = "more-spells" });
            if (hit.IsNone) _log.Warn($"Orbital Strike could not start {template}");
        }
        catch (Exception e) { _log.Warn($"Orbital Strike contact failed: {e.Message}"); }
    }

    internal static string? SkyRefusal(CellBox column, Voxel[]? sky)
    {
        if (column.IsEmpty || sky == null || sky.LongLength != column.Count)
            return "orbital/sky-loading";
        // Unpainted building blocks can have zero fill and report IsAir.
        return sky.Any(v => !v.IsAir || v.IsBuilding) ? "orbital/sky-blocked" : null;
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
            if (!Vfx.Available || !Capabilities.Is("queries.ground")) return;
            if (GroundRim.Surface(Queries.GroundBelow(Above(point, 10), 20)) is { } floor)
                Play("orbital-rockfall", floor);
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
        var wave = false;
        var crown = false;
        VfxHandle light = default;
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
            Play("orbital-target", Above(s.Center, 0.15), windup: s);
            using var rim = GroundRim.Orbital(s.Center, TimeSpan.FromMilliseconds(ImpactMs));
            Play("orbital-gate", top, s);
            Cue("focus", Above(s.Center, 50), s);
            while (_active == s)
            {
                await _scheduler.NextTick();
                if (_active != s || !Allowed(s.Caster)) return;
                long elapsed = Environment.TickCount64 - start;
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
                        // The collar runs continuously on the GPU. Only its small pool of moving
                        // light needs position updates from the server. No emitter restart on a lost packet.
                        Play("orbital-pulse", s.Center, s);
                        light = Play("orbital-wake", point, s);
                        Cue("fall", Above(s.Center, 36), s);
                    }
                    if (!light.IsNone && elapsed >= nextLight)
                    {
                        nextLight = elapsed + 50;
                        try { Vfx.Move(light, point); }
                        catch (Exception e) { Warn(e); light = default; }
                    }
                }
                if (!exploded && elapsed >= ImpactMs && s.Job == null)
                {
                    if (!OrbitalCrater.TryStart(s.Caster, s.Center, true, out s.Job, out var reason))
                    { Tell(s.Caster, reason); return; }
                    exploded = true;
                    impactAt = elapsed;
                    Stop(light, true);
                    s.Windup.Clear(); // all remaining emitters are finite
                    s.Charging.Clear();
                    Play("orbital-detonation", at);
                    Play("orbital-ejecta", at);
                    Cue("break", at);
                    Cue("rolling", Above(s.Center, 6));
                    Shake(s.Center, true);
                    _ = Contact(s, true);
                }
                if (!exploded) continue;
                long sinceImpact = elapsed - impactAt;
                if (!wave && sinceImpact >= 480) { wave = true; Play("orbital-aftershock", at); }
                if (!crown && sinceImpact >= 950) { crown = true; Play("orbital-crown", at); }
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
