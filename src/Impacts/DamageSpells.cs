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

    private static Logger? _log;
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
        foreach (var s in Subscriptions) s.Dispose();
        Subscriptions.Clear();
        lock (Gate) Marks.Clear();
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
