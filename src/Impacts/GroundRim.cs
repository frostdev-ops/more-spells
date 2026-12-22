// SPDX-License-Identifier: MIT
using System.Globalization;
using Kiln;

namespace MoreSpells;

/// <summary>Small, independent contact lights at a zone's real edge. Nothing spans a cliff or a gap.</summary>
internal static class GroundRim
{
    private const string ModId = "more-spells";
    private const int RaysPerStep = 4, MaxZones = 6;
    private static readonly VfxId Glint = VfxId.Named(ModId, "ground-rim");
    // Today's colours. A spell that wears the library's look takes that look's tint instead (looks/show.json, from the recipe).
    private static readonly (string Spell, uint Tint)[] Palette =
    [
        ("ice-storm", 0x82e7ffff), ("healing-grove", 0x86ff8aff), ("slow", 0xffb363ff),
        ("web", 0xc0c9ffff), ("spike-growth", 0xb4e36cff), ("stinking-cloud", 0xcad535ff),
        ("faerie-fire", 0xff7be8ff), ("shatter", 0xffcc98ff), ("void-hunger", 0xbb73ffff),
        ("moonbeam", 0xded4ffff), ("call-lightning", 0x8eb7ffff), ("earthquake", 0xff8839ff),
        ("warding-circle", 0xffd98aff)
    ];

    internal static IEnumerable<string> Spells => Palette.Select(p => p.Spell);

    internal static void SelectGroundZones(Mod mod)
    {
        foreach (var (name, _) in Palette)
        {
            if (!Blocks.UseGroundAim(name))
                mod.Context.Log.Warn($"Could not select ground placement for {name}.");
        }
    }

    internal readonly record struct Field(double Radius, double Seconds, uint Tint, bool Orbital = false);

    internal static bool Stationary(ZoneBlock zone) =>
        zone is { Shape: AreaShape.Circle, FollowsCaster: false, Moves: null };

    /// <summary>The colour of <paramref name="spell"/>'s edge: its look's tint ("#rrggbb"), else today's; null: no rim for this spell.</summary>
    internal static uint? TintOf(string spell, string? look)
    {
        var i = Array.FindIndex(Palette, p => p.Spell == spell);
        if (i < 0) return null;
        return look is ['#', .. var hex] && hex.Length == 6 && uint.TryParse(hex, NumberStyles.HexNumber, null, out var rgb)
            ? rgb << 8 | 0xff : Palette[i].Tint;
    }

    /// <summary>A zone of <paramref name="spell"/> appeared at <paramref name="at"/> (tick thread). This comes from the zone's own signal
    /// (its onCast "SoundZone"), not from what the zone looks like, so it works with any look, also none of the block's own.</summary>
    internal static void Appeared(string spell, WorldPosition at)
    {
        try
        {
            if (TintOf(spell, LookGame.Spell(spell)?.Tint) is not { } tint
                || Blocks.Find(spell, ModId) is not SpellHandle { Block.Delivery: ZoneBlock z } || !Stationary(z)) return;
            Start(at, new(z.Radius, z.Seconds, tint));
        }
        catch (Exception ex) { Warn(ex); }
    }

    private static readonly List<Rim> Active = [];
    private static Logger? _log;

    internal static void Register(Mod mod)
    {
        Active.Clear();
        _log = mod.Context.Log;
        Events.On<ServerStoppingEvent>(_ => Active.Clear());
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
                    lifetime: TimeSpan.FromMilliseconds(Until - now), radius: field.Orbital ? OrbitalStrike.RelayRange : field.Radius > 10 ? 130 : 60);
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
