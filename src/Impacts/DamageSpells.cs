// SPDX-License-Identifier: MIT
// What the evocation and necromancy spells do that blocks can't say, besides Prismatic Spray's roll (PrismaticSpray.cs).
//
// Disintegrate: a creature it kills crumbles to dust. A spell block has no "on kill" trigger, so the hit marks its target through the
// native DisintegrateMark (its block names it with "run"), and a death of a marked creature, by the same caster and soon after, plays the
// dust where it fell. The native runs inside the effect's program, on whichever thread runs it: it only writes the mark, under a lock. The
// death handler runs on the tick thread. The handler is static, so the mod must register this class once:
//     DamageSpells.Register(this);   // in MoreSpellsMod.OnLoad
// Kiln drops the subscription when the mod unloads, and a reload starts these statics afresh; Register clears them all the same.
//
// Disintegrate's dig (its onImpact names the native DisintegrateDig with "run"): a soft blast still breaks player-built blocks (farm soil,
// plant-fibre roofs, Vukah walls) and cracks rough wood and straw, and the game's build rights let a base's own members do that by
// accident, shooting an enemy at home. So the dig only goes through outside every base, BaseMargin metres clear of its box, measured
// across the ground (x and z: nothing under or over a base either). The native runs inside the effect's program, where no tick-thread
// API works, so it reads a copy of the bases' boxes that the tick thread takes once a second (Bases.All). No copy yet, or bases that
// can't be read here (stations.read off, no server world): no dig. A copy is at most a second old.
//
// Disintegrate's ray (its onImpact names the native DisintegrateRay with "run"): the bolt is too quick to see, so where it stops a red ray is
// drawn back to the caster, a row of 2 m pieces (blocks/looks.json: disintegrate-ray) each turned along it. The native only posts the draw
// to the tick thread (Vfx and World.Position are tick-thread APIs). Blink's streak (BlinkLooks) uses the same row with longer pieces.
using System.Numerics;
using Kiln;

namespace MoreSpells;

/// <summary>Disintegrate's mark and the dust of a creature it kills.</summary>
public static class DamageSpells
{
    /// <summary>The game VFX a Disintegrate kill plays where the creature fell: the pickaxe's smash, a burst of grit and dust.</summary>
    internal const string Dust = "VFX_SpecialAbility_Pickaxe_Mine_Smash_Explosion";
    /// <summary>A death this soon after a Disintegrate hit, by the one who cast it, is that hit's kill. The game reports a death in the
    /// step after the blow, so this only has to cover a slow step or two.</summary>
    internal const long KillWindowMs = 1000;
    private const int MaxMarks = 256;

    /// <summary>How far outside a base's box Disintegrate still won't dig, in metres: its 1 m blast and room to spare.</summary>
    internal const double BaseMargin = 4;
    /// <summary>How often the tick thread reads the bases' boxes again.</summary>
    private static readonly TimeSpan BasesEvery = TimeSpan.FromSeconds(1);

    /// <summary>A base's box across the ground (x and z), as the dig check reads it.</summary>
    internal readonly record struct BaseBox(double MinX, double MinZ, double MaxX, double MaxZ);

    /// <summary>One 2 m piece of the ray (blocks/looks.json), laid along its up (+y) like the meteors' trails.</summary>
    internal static readonly VfxId RayPiece = VfxId.Named("more-spells", "disintegrate-ray");
    /// <summary>How long one piece of the ray is, in metres: the pieces are at most this far apart.</summary>
    internal const float RayPieceLength = 2f;
    /// <summary>The most pieces one ray gets: its 50 m reach and some.</summary>
    internal const int MaxRayPieces = 30;
    /// <summary>Where the ray starts: this far over the caster's feet (about the staff's height) and this far toward the target.</summary>
    internal const float RayStartHeight = 1.45f, RayStartAhead = 0.6f;

    private static Logger? _log;
    private static Scheduler? _scheduler;
    // The bases' boxes as of the last read; null while not known. Swapped whole, read from any thread.
    private static BaseBox[]? _bases;
    private static TimeSpan _sinceBases;
    private static readonly List<IDisposable> Subscriptions = [];
    private static readonly object Gate = new();
    private static readonly Dictionary<EntityId, (EntityId Caster, long At)> Marks = new();

    /// <summary>Subscribes the death handler. Call once from the mod's OnLoad (tick thread): <c>DamageSpells.Register(this);</c> A second
    /// call replaces the first, so the handler never runs twice.</summary>
    public static void Register(Mod mod)
    {
        _log = mod.Context.Log;
        _scheduler = mod.Context.Scheduler;
        foreach (var s in Subscriptions) s.Dispose();
        Subscriptions.Clear();
        lock (Gate) Marks.Clear();
        LastRay.Clear();
        Volatile.Write(ref _bases, null);
        _sinceBases = BasesEvery;   // read at the first step
        try { Subscriptions.Add(Events.On<EntityDeathEvent>(OnDeath)); }
        catch (KilnUnavailableException ex) { _log?.Warn($"more-spells: no Disintegrate dust here, deaths are not reported: {ex.Message}"); }
        mod.Context.Tick.Pre -= ReadBases;
        mod.Context.Tick.Pre += ReadBases;
    }

    private static long Now => Environment.TickCount64;

    /// <summary>Disintegrate struck <paramref name="target"/>: remember who cast it, and when. Always true: the hit lands either way.</summary>
    [ImpactNative("DisintegrateMark")]
    public static bool DisintegrateMark(EntityId target, EntityId caster)
    {
        if (target.IsNone) return true;
        var now = Now;
        lock (Gate)
        {
            if (Marks.Count >= MaxMarks)
                foreach (var stale in Marks.Where(m => now - m.Value.At > KillWindowMs).Select(m => m.Key).ToList()) Marks.Remove(stale);
            Marks[target] = (caster, now);
        }
        // the ray to what it struck, should the bolt's stop not report (DisintegrateRay draws it there; one ray a cast either way)
        if (!caster.IsNone && _scheduler is { } scheduler) scheduler.Post(() => DrawRayTo(caster, target));
        return true;
    }

    /// <summary>Whether a death of <paramref name="victim"/> by <paramref name="killer"/> now is a Disintegrate kill. Takes the mark out.</summary>
    internal static bool TakeKill(EntityId victim, EntityId killer)
    {
        (EntityId Caster, long At) mark;
        lock (Gate)
            if (!Marks.Remove(victim, out mark)) return false;
        return Now - mark.At <= KillWindowMs && !killer.IsNone && killer == mark.Caster;
    }

    /// <summary>Disintegrate's dig at <paramref name="position"/> (where the bolt stopped): true lets it through, only when the spot is clear
    /// of every base. Runs inside the effect's program.</summary>
    [ImpactNative("DisintegrateDig")]
    public static bool DisintegrateDig(Vector3 position) => ClearOfBases(position.X, position.Z, Volatile.Read(ref _bases));

    /// <summary>Disintegrate's bolt stopped at <paramref name="position"/>: draw its red ray back to <paramref name="caster"/>, a step later
    /// on the tick thread. Always true: it changes nothing else.</summary>
    [ImpactNative("DisintegrateRay")]
    public static bool DisintegrateRay(EntityId caster, Vector3 position)
    {
        if (caster.IsNone || _scheduler is not { } scheduler) return true;
        scheduler.Post(() => DrawRay(caster, position));
        return true;
    }

    // Tick thread: when each caster's last ray was drawn (a millisecond clock). A bolt that strikes a creature reports both its hit and its
    // stop, a step or two apart: one ray.
    private static readonly Dictionary<EntityId, long> LastRay = new();
    /// <summary>Rays of one caster closer together than this are one cast's.</summary>
    internal const long RayApartMs = 300;

    /// <summary>Tick thread: the ray to <paramref name="target"/>'s middle (1 m over its feet).</summary>
    private static void DrawRayTo(EntityId caster, EntityId target)
    {
        try
        {
            if (World.Position(target) is { } at) DrawRay(caster, new Vector3((float)at.X, (float)at.Y + 1f, (float)at.Z));
        }
        catch (Exception ex)
        {
            _log?.Info($"more-spells: Disintegrate's ray for {caster}: {ex.Message}");
        }
    }

    /// <summary>Tick thread: the ray's pieces, from the caster's staff height to <paramref name="end"/>; once a cast.</summary>
    private static void DrawRay(EntityId caster, Vector3 end)
    {
        if (Traced(LookData.Mine, "disintegrate", "disintegrate-ray")) return;
        try
        {
            var now = Now;
            if (LastRay.TryGetValue(caster, out var last) && now - last < RayApartMs) return;
            if (LastRay.Count >= MaxMarks) LastRay.Clear();
            LastRay[caster] = now;
            if (!Vfx.Available || World.Position(caster) is not { } feet) return;
            foreach (var (mid, turn) in RayPieces(RayStart(feet.ToVector3(), end), end))
                Vfx.PlayAt(RayPiece, WorldPosition.From(mid), turn, lifetime: TimeSpan.FromSeconds(1));
        }
        catch (Exception ex)
        {
            _log?.Info($"more-spells: Disintegrate's ray for {caster}: {ex.Message}");
        }
    }

    // These contacts are cosmetic. Never return false and suppress the hit if
    // the caster, victim or rendering service has gone away before the next tick.
    private static readonly VfxId Vine = VfxId.Named("more-spells", "thorn-tether");
    private static readonly VfxId Arc = VfxId.Named("more-spells", "lightning-trace");
    private static readonly VfxId FrostRay = VfxId.Named("more-spells", "ray-of-frost-trace");

    [ImpactNative("ThornTether")]
    public static bool ThornTether(EntityId caster, EntityId target)
    {
        if (!caster.IsNone && !target.IsNone && !Traced(LookData.Mine, "thorn-lash", "thorn-tether"))
            _scheduler?.Post(() => DrawContact(caster, Vine, target, default, 20));
        return true;
    }

    /// <summary>A spell whose new look draws its own line is left to it (src/Show); today's trail would be a second one.</summary>
    internal static bool Traced(LookData looks, string spell, string today) =>
        looks.Spells.TryGetValue(spell, out var look) && look.Trace.Count > 0 && !look.Keep.Contains(today);

    [ImpactNative("LightningTrace")]
    public static bool LightningTrace(EntityId caster, Vector3 position)
    {
        if (!caster.IsNone && !Traced(LookData.Mine, "lightning-bolt", "lightning-trace"))
            _scheduler?.Post(() => DrawContact(caster, Arc, default, position, 30));
        return true;
    }

    /// <summary>Ray of Frost's bolt stopped at <paramref name="position"/> (a foe or the ground): its ray of frost is drawn back to the
    /// staff, a step later on the tick thread. 47 m: the bolt's 45 m range and the staff's height. Always true: it changes nothing else.</summary>
    [ImpactNative("FrostTrace")]
    public static bool FrostTrace(EntityId caster, Vector3 position)
    {
        if (!caster.IsNone && !Traced(LookData.Mine, "ray-of-frost", "ray-of-frost-trace"))
            _scheduler?.Post(() => DrawContact(caster, FrostRay, default, position, 47));
        return true;
    }

    private static void DrawContact(EntityId caster, VfxId effect, EntityId target, Vector3 end, float reach)
    {
        try
        {
            if (!Vfx.Available || World.Position(caster) is not { } feet) return;
            if (!target.IsNone)
            {
                if (World.Position(target) is not { } victim) return;
                end = victim.ToVector3() + Vector3.UnitY;
            }
            var start = RayStart(feet.ToVector3(), end);
            if (Vector3.Distance(start, end) > reach + 2) return;
            foreach (var (mid, turn) in RayPieces(start, end))
                Vfx.PlayAt(effect, WorldPosition.From(mid), turn, lifetime: TimeSpan.FromSeconds(1));
        }
        catch (Exception ex)
        {
            _log?.Info($"more-spells: contact trail for {caster}: {ex.Message}");
        }
    }

    /// <summary>Where the ray leaves the caster standing at <paramref name="feet"/>: staff height, a little toward <paramref name="end"/>.</summary>
    internal static Vector3 RayStart(Vector3 feet, Vector3 end)
    {
        var start = feet + new Vector3(0, RayStartHeight, 0);
        var flat = new Vector3(end.X - start.X, 0, end.Z - start.Z);
        return flat.LengthSquared() > 0.01f ? start + Vector3.Normalize(flat) * RayStartAhead : start;
    }

    /// <summary>The pieces of a ray from <paramref name="start"/> to <paramref name="end"/>: each one's middle and the turn that lays its
    /// up along the ray, evenly spaced and at most <paramref name="pieceLength"/> apart (<see cref="RayPieceLength"/>), so pieces that long
    /// meet. None for a ray under half a metre; at most <paramref name="maxPieces"/> (<see cref="MaxRayPieces"/>). Blink's streak
    /// (BlinkLooks) lays longer pieces the same way.</summary>
    internal static List<(Vector3 Mid, Quaternion Turn)> RayPieces(Vector3 start, Vector3 end, float pieceLength = RayPieceLength,
        int maxPieces = MaxRayPieces)
    {
        var pieces = new List<(Vector3, Quaternion)>();
        var along = end - start;
        var length = along.Length();
        if (!(length >= 0.5f) || !float.IsFinite(length) || !(pieceLength > 0) || maxPieces < 1) return pieces;
        var dir = along / length;
        var turn = GreaterEvocation.UpTo(dir);
        var count = Math.Min(maxPieces, (int)MathF.Ceiling(length / pieceLength));
        var step = length / count;
        for (var i = 0; i < count; i++) pieces.Add((start + dir * (step * (i + 0.5f)), turn));
        return pieces;
    }

    /// <summary>Whether a dig at (<paramref name="x"/>, <paramref name="z"/>) is at least <see cref="BaseMargin"/> outside every box. Unknown
    /// bases (null) are never clear.</summary>
    internal static bool ClearOfBases(double x, double z, BaseBox[]? bases)
    {
        if (bases is null) return false;
        foreach (var b in bases)
            if (x >= b.MinX - BaseMargin && x <= b.MaxX + BaseMargin && z >= b.MinZ - BaseMargin && z <= b.MaxZ + BaseMargin) return false;
        return true;
    }

    /// <summary>Tick thread, once a second: the bases' boxes for <see cref="DisintegrateDig"/>. Where they can't be read, none are known.</summary>
    private static void ReadBases(in TickInfo tick)
    {
        _sinceBases += tick.ClockDeltaTime;
        if (_sinceBases < BasesEvery) return;
        _sinceBases = TimeSpan.Zero;
        BaseBox[]? boxes = null;
        try
        {
            if (Bases.Available)
                boxes = Bases.All.Select(b => new BaseBox(Math.Min(b.Min.X, b.Max.X), Math.Min(b.Min.Z, b.Max.Z), Math.Max(b.Min.X, b.Max.X), Math.Max(b.Min.Z, b.Max.Z))).ToArray();
        }
        catch (Exception ex) when (ex is KilnUnavailableException or InvalidOperationException or NotSupportedException)
        {
            boxes = null;   // no dig until they can be read
        }
        Volatile.Write(ref _bases, boxes);
    }

    private static void OnDeath(EntityDeathEvent e)
    {
        try
        {
            if (!TakeKill(e.Victim, e.Killer) || e.IsPlayer || !Vfx.Available) return;
            Vfx.PlayAt(VfxId.Game(Dust), e.Position);
        }
        catch (Exception ex)
        {
            _log?.Warn($"more-spells: Disintegrate dust for {e.Victim}: {ex.Message}");
        }
    }
}
