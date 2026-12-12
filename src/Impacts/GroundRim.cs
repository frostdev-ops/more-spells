// SPDX-License-Identifier: MIT
using System.Text.Json;
using Kiln;

namespace MoreSpells;

/// <summary>Small, independent contact lights at a zone's real edge. Nothing spans a cliff or a gap.</summary>
internal static class GroundRim
{
    private const string ModId = "more-spells";
    private const int RaysPerStep = 4, MaxZones = 6;
    private static readonly VfxId Glint = VfxId.Named(ModId, "ground-rim");
    private static readonly (string Spell, uint Tint)[] Palette =
    [
        ("ice-storm", 0x82e7ffff), ("healing-grove", 0x86ff8aff), ("slow", 0xffb363ff),
        ("web", 0xc0c9ffff), ("spike-growth", 0xb4e36cff), ("stinking-cloud", 0xcad535ff),
        ("faerie-fire", 0xff7be8ff), ("shatter", 0xffcc98ff), ("void-hunger", 0xbb73ffff),
        ("moonbeam", 0xded4ffff), ("call-lightning", 0x8eb7ffff), ("earthquake", 0xff8839ff)
    ];

    internal static void SelectGroundZones(Mod mod)
    {
        if (typeof(Blocks).GetMethod("UseGroundAim", [typeof(string)]) is not { } select) return;
        foreach (var (name, _) in Palette)
        {
            if (select.Invoke(null, [name]) is not true)
                mod.Context.Log.Warn($"Could not select ground placement for {name}.");
        }
    }

    internal readonly record struct Field(double Radius, double Seconds, uint Tint, bool Orbital = false);

    // Use the actual carrier the zone spawns, after any aim correction and even on a cast that hits nobody.
    // Its lifetime distinguishes Call Lightning's storm from the same bolt played briefly on each enemy.
    internal static bool Stationary(ZoneBlock zone) =>
        zone is { Shape: AreaShape.Circle, FollowsCaster: false, Moves: null, VfxSpacing: null, Vfx.Loop: false };

    internal static IEnumerable<Guid> Carriers(string lowered, Guid visual, double seconds)
    {
        using var json = JsonDocument.Parse(lowered);
        if (!json.RootElement.TryGetProperty("templates", out var templates)) yield break;
        foreach (var entry in templates.EnumerateArray())
        {
            if (entry.TryGetProperty("fields", out var fields) &&
                fields.TryGetProperty("VfxComponentResource.vfx", out var fx) && fx.TryGetGuid(out var id) && id == visual &&
                fields.TryGetProperty("LifeTime.lifeTime", out var life) && Math.Abs(life.GetDouble() - seconds) < 0.001)
                yield return entry.GetProperty("guid").GetGuid();
        }
    }

    internal static Dictionary<Guid, Field> Bind()
    {
        var result = new Dictionary<Guid, Field>();
        foreach (var (spell, tint) in Palette)
        {
            if (Blocks.Find(spell, ModId) is not SpellHandle { Block.Delivery: ZoneBlock z } || !Stationary(z) ||
                Blocks.Find(z.Vfx!.Name, ModId) is not VfxBlockHandle vfx || Blocks.Lowered(spell, ModId) is not { } data)
                continue;
            foreach (var id in Carriers(data, vfx.Guid, z.Vfx.Seconds ?? z.Seconds))
                result[id] = new(z.Radius, z.Seconds, tint);
        }
        return result;
    }

    private static readonly List<Rim> Active = [];
    private static Logger? _log;

    internal static void Register(Mod mod)
    {
        Active.Clear();
        _log = mod.Context.Log;
        Dictionary<Guid, Field>? zones = null;
        Events.On<ImpactNativeEvent>(e =>
        {
            if (e is not ImpactSpawnEvent { Error: 0 } spawn || spawn.Spawned.IsNone || spawn.ArgBytes(6).Length < 24) return;
            try
            {
                zones ??= Bind();
                if (zones.TryGetValue(spawn.Template, out var field)) Start(spawn.Position, field);
            }
            catch (Exception ex) { Warn(ex); }
        });
        Events.On<ServerStoppingEvent>(_ => { Active.Clear(); zones = null; });
        mod.Context.Tick.Pre += Update;
    }

    // A canceled strike disposes this early. All plays also have a finite deadline on each client.
    internal static IDisposable? Orbital(WorldPosition at, TimeSpan warning) =>
        Start(at, new(OrbitalCrater.Radius, warning.TotalSeconds, 0x6deeffff, Orbital: true));

    private static Rim? Start(WorldPosition at, Field field)
    {
        try
        {
            // Reserve one slot for Orbital Strike even when several players have tiled the ground with zones.
            if (Active.Count >= (field.Orbital ? MaxZones + 1 : MaxZones) || !Vfx.Available) return null;
            var rim = new Rim(at, field);
            Active.Add(rim);
            return rim;
        }
        catch (Exception ex) { Warn(ex); return null; }
    }

    private static void Warn(Exception ex)
    {
        _log?.Warn($"More Spells could not draw the terrain markers. {ex.Message}");
        _log = null;
    }

    // Place four cardinal points first, then fill between them. One budget across all casters,
    // leaving the rest of the server's shared ray budget for aiming, sight and movement.
    internal static int Count(double radius) => 4 * Math.Clamp((int)Math.Ceiling(radius / 2), 2, 5);

    internal static WorldPosition Sample(WorldPosition center, double radius, int i)
    {
        var angle = (i % 4) * Math.PI / 2 + (i / 4) * Math.Tau / Count(radius);
        return center with { X = center.X + radius * Math.Cos(angle), Z = center.Z + radius * Math.Sin(angle) };
    }

    // A zero-distance hit means the ray began *inside* solid ground. Never substitute a guessed height.
    internal static WorldPosition? Surface(VoxelRayResult ray) =>
        ray is { Ok: true, Hit: { Distance: > 0 } hit } ? hit.Position : null;

    private sealed class Rim(WorldPosition center, Field field) : IDisposable
    {
        internal readonly long Until = Environment.TickCount64 + (long)(field.Seconds * 1000);
        internal long Next;
        private int _index;
        private readonly (VfxHandle Handle, double Y)[] _marks = new (VfxHandle, double)[Count(field.Radius)];
        private readonly VfxParams _tint = new VfxParams().Set("color", Color.FromRgba(field.Tint));

        internal bool Probe(long now)
        {
            if (!Capabilities.Is("queries.ground")) return false;
            var point = Sample(center, field.Radius, _index);
            var rise = Math.Clamp(field.Radius * 0.5, 1.5, 5);
            var ray = Queries.GroundBelow(point with { Y = point.Y + rise }, 2 * rise);
            if (!ray.Ok && ray.Reason == "BudgetExceeded") return false;
            var floor = Surface(ray);
            ref var mark = ref _marks[_index];
            if (!mark.Handle.IsNone && (floor == null || Math.Abs(mark.Y - floor.Value.Y) > 0.1))
            {
                Vfx.Stop(mark.Handle, immediate: true);
                mark = default;
            }
            if (mark.Handle.IsNone && floor is { } at && Until - now > 90)
            {
                var handle = Vfx.PlayAt(Glint, at, scale: field.Orbital ? 3 : field.Radius > 10 ? 2 : 1, parameters: _tint,
                    lifetime: TimeSpan.FromMilliseconds(Until - now), radius: field.Radius > 10 ? 130 : 60);
                mark = (handle, at.Y);
            }
            if (++_index == _marks.Length)
            {
                _index = 0;
                Next = now + 900; // Recheck excavated ground. Unchanged points send no further messages.
            }
            return true;
        }

        public void Dispose()
        {
            if (!Active.Remove(this) || Environment.TickCount64 >= Until) return;
            foreach (var (handle, _) in _marks)
            {
                try { if (!handle.IsNone) Vfx.Stop(handle, immediate: true); }
                catch (Exception ex) { Warn(ex); }
            }
        }
    }

    private static void Update(in TickInfo tick)
    {
        if (Active.Count == 0) return;
        long now = Environment.TickCount64;
        int budget = RaysPerStep;
        for (int i = Active.Count - 1; i >= 0; --i)
        {
            var rim = Active[i];
            if (now >= rim.Until) { Active.RemoveAt(i); continue; }
            try
            {
                while (rim.Next <= now && budget > 0)
                {
                    --budget;
                    if (!rim.Probe(now)) return;
                }
            }
            catch (Exception ex) { Warn(ex); rim.Dispose(); }
        }
    }
}
