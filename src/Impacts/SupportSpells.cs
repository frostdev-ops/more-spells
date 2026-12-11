// SPDX-License-Identifier: MIT
// What the abjuration, healing and martial spells do that blocks can't say. Their blocks name the natives with "run".
//
// A native runs inside the effect program: no tick-thread API there. So each one only posts a SupportActionEvent (Events.Enqueue is for any
// thread), and the handlers below do the work on the tick thread. The handlers are static, so the mod must register this class once:
//     SupportSpells.Register(this);   // in MoreSpellsMod.OnLoad
using Kiln;

namespace MoreSpells;

/// <summary>What a spell asked for.</summary>
public enum SupportAction
{
    /// <summary>Greater Invisibility's status began: hold the player out of enemy sight.</summary>
    InvisibleOn,
    /// <summary>Greater Invisibility's status ended: let go.</summary>
    InvisibleOff,
    /// <summary>Hunter's Mark hit something: remember who marked it.</summary>
    Marked,
}

/// <summary>A native posts this for the tick thread to handle.</summary>
/// <param name="Action">What was asked.</param>
/// <param name="Who">The caster, or whoever has the status.</param>
/// <param name="Other">The target, for a mark; none otherwise.</param>
public sealed class SupportActionEvent(SupportAction Action, EntityId Who, EntityId Other) : KilnEvent
{
    /// <summary>What was asked.</summary>
    public SupportAction Action { get; } = Action;
    /// <summary>The caster, or whoever has the status.</summary>
    public EntityId Who { get; } = Who;
    /// <summary>The target of a mark.</summary>
    public EntityId Other { get; } = Other;
}

/// <summary>The natives and the handlers of Greater Invisibility, Hunter's Mark, Searing Strike and Thunder Strike.</summary>
public static class SupportSpells
{
    private const string Mod = "more-spells";

    /// <summary>How long a mark lasts: the seconds of the status "hunters-mark-mark", which this must equal.</summary>
    public const int MarkSeconds = 30;
    /// <summary>A second ready-hit within this many ms of the first is the same blow (a swing can land twice in a step).</summary>
    private const long SameBlowMs = 1000;

    private static Logger? _log;

    /// <summary>Subscribes the handlers. Call once from the mod's OnLoad: <c>SupportSpells.Register(this);</c> Each one on its own: an event
    /// this game does not produce (a capability that is off) must not take the others with it.</summary>
    public static void Register(Mod mod)
    {
        _log = mod.Context.Log;
        Subscribe<SupportActionEvent>(OnAction);
        Subscribe<EntityDeathEvent>(OnDeath);
        Subscribe<EntityDamagedEvent>(OnDamaged);
    }

    private static void Subscribe<T>(Action<T> handler) where T : KilnEvent
    {
        try { Events.On(handler); }
        catch (KilnUnavailableException ex) { _log?.Warn($"more-spells: {typeof(T).Name} is not available here: {ex.Message}"); }
    }

    // -------------------------------------------------------------------------------------------------- natives -----
    // Each answers true at once and leaves the work to the handlers, a step later.

    /// <summary>The "greater-invisibility-veil" status began; its owner is the target.</summary>
    [ImpactNative("GreaterInvisibilityOn")]
    public static bool GreaterInvisibilityOn(EntityId target) => Post(SupportAction.InvisibleOn, target, EntityId.None);

    /// <summary>The "greater-invisibility-veil" status ended (its seconds ran out, or it was taken off).</summary>
    [ImpactNative("GreaterInvisibilityOff")]
    public static bool GreaterInvisibilityOff(EntityId target) => Post(SupportAction.InvisibleOff, target, EntityId.None);

    /// <summary>Hunter's Mark struck a creature.</summary>
    [ImpactNative("HuntersMarkApply")]
    public static bool HuntersMarkApply(EntityId caster, EntityId target) => Post(SupportAction.Marked, caster, target);

    private static bool Post(SupportAction action, EntityId who, EntityId other)
    {
        if (who.IsNone) return false;
        Events.Enqueue(new SupportActionEvent(action, who, other));
        return true;
    }

    // ------------------------------------------------------------------------------------------------- handlers -----

    private static long Now => Environment.TickCount64;

    private static readonly Dictionary<EntityId, IDisposable> Veils = new();
    private sealed record Mark(EntityId Caster, long Until);
    private static readonly Dictionary<EntityId, Mark> Marks = new();

    private static void OnAction(SupportActionEvent e)
    {
        try
        {
            switch (e.Action)
            {
                case SupportAction.InvisibleOn: Veil(e.Who, true); break;
                case SupportAction.InvisibleOff: Veil(e.Who, false); break;
                case SupportAction.Marked: Remember(e.Who, e.Other); break;
            }
        }
        catch (Exception ex)
        {
            _log?.Warn($"more-spells: {e.Action} for {e.Who}: {ex.Message}");
        }
    }

    // Greater Invisibility: the hold on enemy aim is Combat.Shelter. One per player: a second cast takes the new one first and lets the
    // old one go, so the player is never exposed in between.
    private static void Veil(EntityId who, bool on)
    {
        Veils.Remove(who, out var old);
        if (on && Players.IsPlayer(who)) Veils[who] = Combat.Shelter(who);
        old?.Dispose();
    }

    // Hunter's Mark: who marked what, until the status ends.
    private static void Remember(EntityId caster, EntityId target)
    {
        if (target.IsNone) return;
        if (Marks.Count > 64)
        {
            var now = Now;
            foreach (var stale in Marks.Where(m => m.Value.Until < now).Select(m => m.Key).ToList()) Marks.Remove(stale);
        }
        Marks[target] = new Mark(caster, Now + MarkSeconds * 1000L);
    }

    /// <summary>A marked creature died: the one who marked it gets 10 mana, from the status "hunters-mark-refund".</summary>
    private static void OnDeath(EntityDeathEvent e)
    {
        try
        {
            if (!Marks.Remove(e.Victim, out var mark) || mark.Until < Now) return;
            if (!Players.IsPlayer(mark.Caster)) return;
            if (Blocks.Find("hunters-mark-refund", Mod) is not { } refund) return;
            _ = RefundAsync(mark.Caster, refund.Guid);
        }
        catch (Exception ex)
        {
            _log?.Warn($"more-spells: a marked creature died ({e.Victim}): {ex.Message}");
        }
    }

    private static async Task RefundAsync(EntityId caster, Guid status)
    {
        try { await Abilities.ApplyBuff(caster, status, TimeSpan.FromSeconds(1), caster); }
        catch (Exception ex) { _log?.Warn($"more-spells: no mana back for {caster}: {ex.Message}"); }
    }

    // ---- Searing Strike and Thunder Strike ----
    // The next melee or bow hit by someone with a "ready" status: the status is the mark, the hit is seen as the game reports it (a
    // creature lost health, to a player whose hit came from a weapon, a shield or an arrow, not from a spell), then the "ready" status is
    // taken off and the strike's own status goes on the target with the player as its source, so the extra damage is the player's.

    private sealed record Strike(string Ready, string Brand);
    private static readonly Strike[] Strikes =
    [
        new("searing-strike-ready", "searing-strike-burn"),
        new("thunder-strike-ready", "thunder-strike-shock"),
    ];
    private static readonly Dictionary<(EntityId, string), long> Spent = new();

    private static void OnDamaged(EntityDamagedEvent e)
    {
        try
        {
            if (e.IsPlayer || e.Amount <= 0 || e.HealthMax <= 0 || !e.Attacker.IsPlayer) return;
            if ((e.Flags & HitFlags.Healing) != 0) return;
            var buffs = Abilities.BuffsOf(e.Attacker);
            if (buffs.Count == 0) return;
            List<Strike>? ready = null;
            foreach (var strike in Strikes)
                if (Blocks.Find(strike.Ready, Mod) is { } block && buffs.Any(b => b.Id == block.Id))
                    (ready ??= []).Add(strike);
            if (ready == null) return;
            var cause = Abilities.CauseOf(e);
            if (cause.Kind != HitCauseKind.Direct || !IsWeaponOrArrow(cause.Item)) return;
            var now = Now;
            foreach (var strike in ready)
            {
                if (Spent.TryGetValue((e.Attacker, strike.Ready), out var at) && now - at < SameBlowMs) continue;
                Spent[(e.Attacker, strike.Ready)] = now;
                if (Blocks.Find(strike.Ready, Mod) is { } block) _ = Abilities.RemoveBuff(e.Attacker, block.Guid);
                if (Blocks.Find(strike.Brand, Mod) is { } brand) _ = BrandAsync(e.Target, brand.Guid, e.Attacker);
            }
            if (Spent.Count > 64)
                foreach (var stale in Spent.Where(s => now - s.Value > 60_000).Select(s => s.Key).ToList()) Spent.Remove(stale);
        }
        catch (Exception ex)
        {
            _log?.Warn($"more-spells: a strike on {e.Target}: {ex.Message}");
        }
    }

    private static async Task BrandAsync(EntityId target, Guid status, EntityId by)
    {
        try { await Abilities.ApplyBuff(target, status, null, by); }
        catch (Exception ex) { _log?.Warn($"more-spells: no strike on {target}: {ex.Message}"); }
    }

    /// <summary>A hit of a melee weapon, a shield or an arrow: by the game's item names, since the hit carries no melee or ranged class here.
    /// A staff, a wand and a spell's charge are magic: not a strike's to take.</summary>
    private static bool IsWeaponOrArrow(ItemId item)
    {
        if (item.IsNone) return false;
        var name = Items.Get(item)?.Name;
        if (name == null) return false;
        if (name.Contains("_Spell_", StringComparison.OrdinalIgnoreCase)) return false;
        if (name.StartsWith("Weapon_", StringComparison.OrdinalIgnoreCase))
            return !name.Contains("Staff", StringComparison.OrdinalIgnoreCase) && !name.Contains("Wand", StringComparison.OrdinalIgnoreCase);
        if (name.StartsWith("Shield_", StringComparison.OrdinalIgnoreCase)) return true;
        return name.StartsWith("Ammo_", StringComparison.OrdinalIgnoreCase) && name.Contains("_Arrow_", StringComparison.OrdinalIgnoreCase);
    }
}
