// SPDX-License-Identifier: MIT
using System.Numerics;
using Kiln;

namespace MoreSpells;

/// <summary>One fixed point for the entire sequence. The server owns the clock, permissions,
/// terrain jobs and damage. The camera is read once, before the first light appears.</summary>
public sealed class OrbitalStrike
{
    internal const string Name = "orbital-strike";
    internal const float Height = 85, Reach = 100, BlastRadius = 35;
    internal const int BeamMs = 1400, PulseMs = 2450, ImpactMs = 3800;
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

    private static void Tell(EntityId who, string message)
    {
        if (Chat.Available && Players.Available && Players.IsPlayer(who)) Chat.Tell(who, $"Orbital Strike • {message}");
    }

    // A separate command keeps the item out of loot, recipe discovery and /spells tiers.
    private void Give(CommandContext c)
    {
        if (!c.Source.IsPlayer || !Allowed(c.Source.Player))
        {
            c.Reply("Orbital Strike is only available to players in creative mode.");
            return;
        }
        var who = c.Source.Player;
        if (!Items.Available || Blocks.Find(Name, "more-spells") is not SpellHandle item ||
            Items.Read(who) is not { Initialized: true } bag)
        {
            c.Reply("Wait for the world and your inventory to finish loading.");
            return;
        }
        if (bag.Slots.Any(s => s.Item.Value == item.Id && s.Count > 0) || !_giving.Add(who))
        {
            c.Reply("You already have Orbital Strike. Select it with a staff equipped.");
            return;
        }
        _ = GiveOne(who, new ItemId(item.Id));
    }

    private async Task GiveOne(EntityId who, ItemId id)
    {
        try
        {
            var result = await Items.Give(who, id);
            Tell(who, result.Ok ? "Equip a staff and aim at open ground. The blast removes terrain." : result.Message);
        }
        catch (Exception e) { Tell(who, e.Message); }
        finally { _giving.Remove(who); }
    }

    private void Begin(EntityId who)
    {
        if (!Allowed(who)) { Tell(who, "Creative mode is required."); return; }
        if (_active != null || Environment.TickCount64 < _ready)
        {
            Tell(who, "The sky is still clearing. Wait a moment before casting again.");
            return;
        }
        try
        {
            if (GroundAim.At(who, Reach) is not { OnGround: true } aim || aim.Distance > Reach + 0.5)
            {
                Tell(who, "Aim at open ground within 100 m.");
                return;
            }
            var ground = Queries.GroundBelow(Above(aim.Position, 2), 7);
            if (!ground.Ok || ground.Hit is not { } hit)
            {
                Tell(who, "Aim at a loaded ground surface.");
                return;
            }
            var center = hit.Position;
            if (!OrbitalCrater.CanCarve(who, center, out var reason)) { Tell(who, reason); return; }
            _active = new Strike(who, center);
            _ = Run(_active);
        }
        catch (Exception e) { Tell(who, $"Could not lock the target. {e.Message}"); }
    }

    internal static WorldPosition Above(WorldPosition at, double height) => at with { Y = at.Y + height };

    internal static WorldPosition PulseAt(WorldPosition target, long elapsedMs)
    {
        var u = Math.Clamp((elapsedMs - PulseMs) / (double)(ImpactMs - PulseMs), 0, 1);
        return Above(target, Height * (1 - u * (0.32 + 0.68 * u)));
    }

    private VfxHandle Play(string name, WorldPosition at, Quaternion? turn = null, Strike? windup = null)
    {
        try
        {
            if (!Vfx.Available) return default;
            var h = Vfx.PlayAt(VfxId.Named("more-spells", name), at, turn,
                lifetime: windup == null ? null : TimeSpan.FromSeconds(5), radius: RelayRange);
            if (!h.IsNone) windup?.Windup.Add(h);
            return h;
        }
        catch (Exception e) { Warn(e); return default; }
    }

    private void Warn(Exception e)
    {
        if (!_warned) _log.Warn($"Orbital Strike visual unavailable: {e.Message}");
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
    }

    private void Beam(Strike s)
    {
        // Each 30 m segment overlaps its neighbours by 1.67 m. Three planes keep the core in view
        // regardless of camera azimuth. Yaw the next segment's filaments midway between the last.
        for (int i = 0; i < 3; ++i)
        {
            var at = Above(s.Center, (i + 0.5) * Height / 3);
            for (int j = 0; j < 3; ++j)
                Play("orbital-column", at, Quaternion.CreateFromAxisAngle(Vector3.UnitY, (j + i * 0.5f) * MathF.PI / 3), s);
            Play("orbital-current", at, windup: s);
        }
        Play("orbital-scorch", Above(s.Center, 0.3), windup: s);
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
            if (_active != s || !Allowed(s.Caster)) return;
            // The game's sound and flash only. No second hit, terrain edit or push.
            var flash = await Explosions.Explode(at, new ExplosionSpec
            {
                Owner = s.Caster, Radius = final ? 8 : 3, Targets = ExplosionTargets.NotFriends,
                Damage = default, PushBack = PushBack.None, Look = final ? ExplosionLook.BombCrate : ExplosionLook.Fireball
            });
            if (!flash.Exploded) _log.Warn($"Orbital Strike flash refused: {flash.Reason}");
        }
        catch (Exception e) { _log.Warn($"Orbital Strike contact failed: {e.Message}"); }
    }

    internal static string? SkyRefusal(CellBox column, Voxel[]? sky)
    {
        if (column.IsEmpty || sky == null || sky.LongLength != column.Count)
            return "The sky above the target hasn't loaded yet.";
        // Unpainted building blocks can have zero fill and report IsAir.
        return sky.Any(v => !v.IsAir || v.IsBuilding) ? "Choose open sky above the beam." : null;
    }

    private async Task Run(Strike s)
    {
        var at = Above(s.Center, 0.8);
        var beam = false;
        var descending = false;
        var movePulse = true;
        long nextFlash = PulseMs;
        var exploded = false;
        var wave = false;
        var crown = false;
        VfxHandle pulse = default;
        try
        {
            // Long collision rays can report NotLoaded even with a loaded tile. Read the actual
            // voxel column (at most 169 cells) before starting the clock or any effects.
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
            Play("orbital-gate", Above(s.Center, Height), Quaternion.CreateFromAxisAngle(Vector3.UnitX, -MathF.PI / 2), s);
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
                            Tell(s.Caster, $"The terrain edit stopped. {result.Reason}");
                            _log.Warn($"Orbital Strike job failed: {result.Reason}, rollback complete: {result.RollbackComplete}");
                            return;
                        }
                        _log.Info($"Orbital Strike {(exploded ? "crater" : "sear")} changed {job.Progress.CellsChanged} cells at {s.Center}");
                    }
                    else if (elapsed > (exploded ? 18000 : ImpactMs))
                    {
                        Tell(s.Caster, "The ground was too slow to respond. Stopping the strike.");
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
                        pulse = Play("orbital-pulse", point, windup: s);
                    }
                    if (movePulse && !pulse.IsNone)
                    {
                        try { movePulse = Vfx.Move(pulse, point) is VfxMoveResult.Moved or VfxMoveResult.Sent; }
                        catch (Exception e) { Warn(e); movePulse = false; }
                    }
                    // Without a working move channel, step the same emitter down the beam. Limit
                    // the restart rate and retire each old play so no lights remain in the sky.
                    if (!movePulse && elapsed >= nextFlash)
                    {
                        Stop(pulse, true);
                        pulse = Play("orbital-pulse", point, windup: s);
                        nextFlash = elapsed + 150;
                    }
                }
                if (!exploded && elapsed >= ImpactMs && s.Job == null)
                {
                    if (!OrbitalCrater.TryStart(s.Caster, s.Center, true, out s.Job, out var reason))
                    { Tell(s.Caster, reason); return; }
                    exploded = true;
                    Stop(pulse, false);
                    s.Windup.Clear(); // all remaining emitters are finite
                    Play("orbital-detonation", at);
                    _ = Contact(s, true);
                }
                if (exploded && !wave && elapsed >= ImpactMs + 320) { wave = true; Play("orbital-aftershock", at); }
                if (wave && !crown && elapsed >= ImpactMs + 700) { crown = true; Play("orbital-crown", at); }
                if (crown && s.Job == null) return;
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception e)
        {
            _log.Warn($"Orbital Strike stopped: {e.Message}");
            Tell(s.Caster, "Could not finish the strike.");
        }
        finally { Abort(s); }
    }
}
