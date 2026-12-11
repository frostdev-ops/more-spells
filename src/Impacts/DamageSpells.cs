// SPDX-License-Identifier: MIT
// What the evocation and necromancy spells do that blocks can't say, besides Prismatic Spray's roll (PrismaticSpray.cs).
//
// Disintegrate: a creature it kills crumbles to dust. A spell block has no "on kill" trigger, so the hit marks its target through the
// native DisintegrateMark (its block names it with "run"), and a death of a marked creature, by the same caster and soon after, plays the
// dust where it fell. The native runs inside the effect's program, on whichever thread runs it: it only writes the mark, under a lock. The
// death handler runs on the tick thread. The handler is static, so the mod must register this class once:
//     DamageSpells.Register(this);   // in MoreSpellsMod.OnLoad
// Kiln drops the subscription when the mod unloads, and a reload starts these statics afresh; Register clears them all the same.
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

    private static Logger? _log;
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
        try { Subscriptions.Add(Events.On<EntityDeathEvent>(OnDeath)); }
        catch (KilnUnavailableException ex) { _log?.Warn($"more-spells: no Disintegrate dust here, deaths are not reported: {ex.Message}"); }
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
