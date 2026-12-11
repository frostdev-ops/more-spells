// SPDX-License-Identifier: MIT
// What the abjuration, healing and martial spells do that blocks can't say. Their blocks name the natives with "run".
//
// A native runs inside the effect program: no tick-thread API there. So each one only posts a SupportActionEvent (Events.Enqueue is for any
// thread), and the handlers below do the work on the tick thread. The handlers are static, so the mod must register this class once:
//     SupportSpells.Register(this);   // in MoreSpellsMod.OnLoad
// Kiln drops the subscriptions and the Shelter holds when the mod unloads; Register starts from empty state again.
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
    /// <summary>Mana a kill of a marked creature gives back to whoever marked it.</summary>
    public const int MarkRefund = 10;
    /// <summary>A second ready-hit within this many ms of the first is the same blow (a swing can land on several creatures, and the
    /// "ready" status takes about three steps to come off).</summary>
    private const long SameBlowMs = 1000;

    private static Logger? _log;
    private static readonly List<IDisposable> Subscriptions = [];

    /// <summary>Subscribes the handlers. Call once from the mod's OnLoad (tick thread): <c>SupportSpells.Register(this);</c> A second call
    /// replaces the first, so no handler ever runs twice. Each event on its own: one this game does not produce (a capability that is off)
    /// must not take the others with it.</summary>
    public static void Register(Mod mod)
    {
        _log = mod.Context.Log;
        foreach (var s in Subscriptions) s.Dispose();
        Subscriptions.Clear();
        Clear();
        Subscribe<SupportActionEvent>(OnAction);
        Subscribe<EntityDeathEvent>(OnDeath);
        Subscribe<EntityDamagedEvent>(OnDamaged);
        Subscribe<PlayerLeftEvent>(OnLeft);
        VeilPlayersStillVeiled();
    }

    private static void Subscribe<T>(Action<T> handler) where T : KilnEvent
    {
        try { Subscriptions.Add(Events.On(handler)); }
        catch (KilnUnavailableException ex) { _log?.Warn($"more-spells: {typeof(T).Name} is not available here: {ex.Message}"); }
    }

    private static void Clear()
    {
        foreach (var hold in Veils.Values) hold.Dispose();
        Veils.Clear();
        Marks.Clear();
        Spent.Clear();
        Handles.Clear();
    }

    // -------------------------------------------------------------------------------------------------- natives -----
    // Each answers at once and leaves the work to the handlers, a step later.

    /// <summary>The "greater-invisibility-veil" status began; its owner is the target.</summary>
    [ImpactNative("GreaterInvisibilityOn")]
    public static bool GreaterInvisibilityOn(EntityId target) => Post(SupportAction.InvisibleOn, target, EntityId.None);

    /// <summary>The "greater-invisibility-veil" status ended: its seconds ran out, or it was taken off.</summary>
    [ImpactNative("GreaterInvisibilityOff")]
    public static bool GreaterInvisibilityOff(EntityId target) => Post(SupportAction.InvisibleOff, target, EntityId.None);

    /// <summary>Hunter's Mark struck a creature. Always true: the mark goes on whether or not there is a caster to pay back.</summary>
    [ImpactNative("HuntersMarkApply")]
    public static bool HuntersMarkApply(EntityId caster, EntityId target)
    {
        if (!target.IsNone) Post(SupportAction.Marked, caster, target);
        return true;
    }

    private static bool Post(SupportAction action, EntityId who, EntityId other)
    {
        if (who.IsNone) return false;
        Events.Enqueue(new SupportActionEvent(action, who, other));
        return true;
    }

    // ------------------------------------------------------------------------------------------------- handlers -----
    // All on the tick thread: the state below is only touched there.

    private static long Now => Environment.TickCount64;

    /// <summary>This mod's blocks by name, found once. A status's <c>Id</c> is its game buff's id (FNV-1a of the GUID it lowers to: Kiln
    /// clones the buff under the handle's GUID), which <c>EntityBuff.Id</c> is compared with.</summary>
    private static readonly Dictionary<string, BlockHandle> Handles = new();
    private static BlockHandle? Block(string name)
    {
        if (Handles.TryGetValue(name, out var known)) return known;
        if (Blocks.Find(name, Mod) is not { } found) return null;
        return Handles[name] = found;
    }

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

    // Greater Invisibility: the hold on enemy aim is Combat.Shelter. One per player: a status applied again takes the new hold first and
    // lets the old one go, so the player is never exposed in between; whatever ends it (its time, a removal, a death) lets go.
    private static void Veil(EntityId who, bool on)
    {
        Veils.Remove(who, out var old);
        try
        {
            if (on && Players.IsPlayer(who)) Veils[who] = Combat.Shelter(who);
        }
        finally
        {
            old?.Dispose();
        }
    }

    // After a reload the status can still be on a player while Kiln has dropped the old holds: hold them again.
    private static void VeilPlayersStillVeiled()
    {
        try
        {
            if (Players.All.Count == 0 || Block("greater-invisibility-veil") is not { } veil) return;
            foreach (var p in Players.All)
                if (Abilities.BuffsOf(p.Entity).Any(b => b.Id == veil.Id)) Veil(p.Entity, true);
        }
        catch (Exception ex)
        {
            _log?.Warn($"more-spells: could not hold the players who still have Greater Invisibility: {ex.Message}");
        }
    }

    // Hunter's Mark: who marked what, until the status ends.
    private static void Remember(EntityId caster, EntityId target)
    {
        if (Marks.Count > 64)
        {
            var now = Now;
            foreach (var stale in Marks.Where(m => m.Value.Until < now).Select(m => m.Key).ToList()) Marks.Remove(stale);
        }
        Marks[target] = new Mark(caster, Now + MarkSeconds * 1000L);
    }

    /// <summary>A death. A marked creature: the one who marked it gets <see cref="MarkRefund"/> mana, once (the mark is taken out
    /// first). A player: their veil and their spent strikes go.</summary>
    private static void OnDeath(EntityDeathEvent e)
    {
        try
        {
            if (e.IsPlayer) { Forget(e.Victim, leaving: false); return; }
            if (!Marks.Remove(e.Victim, out var mark) || mark.Until < Now) return;
            if (!Players.IsPlayer(mark.Caster)) return;
            if (!Abilities.Attributes.Add(mark.Caster, AbilityResource.Mana, MarkRefund))
                _log?.Warn($"more-spells: no mana back for {mark.Caster}: it has no mana");
        }
        catch (Exception ex)
        {
            _log?.Warn($"more-spells: a death ({e.Victim}): {ex.Message}");
        }
    }

    /// <summary>A player left: nothing of theirs is kept, so whoever gets their entity id next starts clean.</summary>
    private static void OnLeft(PlayerLeftEvent e)
    {
        try { Forget(e.Player.Entity, leaving: true); }
        catch (Exception ex) { _log?.Warn($"more-spells: a player left: {ex.Message}"); }
    }

    private static void Forget(EntityId player, bool leaving)
    {
        if (player.IsNone) return;
        if (Veils.Remove(player, out var hold)) hold.Dispose();
        foreach (var key in Spent.Keys.Where(k => k.Player == player).ToList()) Spent.Remove(key);
        if (leaving)
            foreach (var key in Marks.Where(m => m.Value.Caster == player).Select(m => m.Key).ToList()) Marks.Remove(key);
    }

    // ---- Searing Strike and Thunder Strike ----
    // The next melee or bow hit by someone with a "ready" status: the status is the mark, the hit is seen as the game reports it (a
    // creature the player fights lost health, to a hit from a weapon, a shield or an arrow, not from a spell), then the "ready" status is
    // taken off and the strike's own status goes on the target with the player as its source, so the extra damage is the player's.
    // That status's own damage is no weapon hit (and the "ready" status is gone or spent by then), so a strike never sets off another.

    private sealed record Strike(string Ready, string Brand);
    private static readonly Strike[] Strikes =
    [
        new("searing-strike-ready", "searing-strike-burn"),
        new("thunder-strike-ready", "thunder-strike-shock"),
    ];
    private static readonly Dictionary<(EntityId Player, string Ready), long> Spent = new();

    private static void OnDamaged(EntityDamagedEvent e)
    {
        try
        {
            if (e.IsPlayer || e.Amount <= 0 || e.HealthMax <= 0 || e.Target.IsNone || !e.Attacker.IsPlayer) return;
            if ((e.Flags & HitFlags.Healing) != 0) return;
            var buffs = Abilities.BuffsOf(e.Attacker);
            if (buffs.Count == 0) return;
            List<(Strike Strike, BlockHandle Ready)>? ready = null;
            foreach (var strike in Strikes)
                if (Block(strike.Ready) is { } block && buffs.Any(b => b.Id == block.Id))
                    (ready ??= []).Add((strike, block));
            if (ready == null) return;
            if (!IsFoe(e.Attacker, e.Target)) return;
            var cause = Abilities.CauseOf(e);
            if (cause.Kind != HitCauseKind.Direct || !IsWeaponOrArrow(cause.Item)) return;
            var now = Now;
            foreach (var (strike, block) in ready)
            {
                if (Spent.TryGetValue((e.Attacker, strike.Ready), out var at) && now - at < SameBlowMs) continue;
                Spent[(e.Attacker, strike.Ready)] = now;
                _ = TakeOffAsync(e.Attacker, block.Guid, strike.Ready);
                if (Block(strike.Brand) is { } brand) _ = BrandAsync(e.Target, brand.Guid, e.Attacker);
            }
            if (Spent.Count > 64)
                foreach (var stale in Spent.Where(s => now - s.Value > 60_000).Select(s => s.Key).ToList()) Spent.Remove(stale);
        }
        catch (Exception ex)
        {
            _log?.Warn($"more-spells: a strike on {e.Target}: {ex.Message}");
        }
    }

    /// <summary>A creature the player fights: a training dummy, a wolf, a Vukah; not a pot, a tree, a pet or a villager. Without kiln.npcai
    /// there is no answer, and every creature counts.</summary>
    private static bool IsFoe(EntityId player, EntityId target) =>
        Factions.TryBetween(player, target) is { } relation ? relation.Fights : !Factions.Available;

    private static async Task TakeOffAsync(EntityId player, Guid status, string name)
    {
        try
        {
            var r = await Abilities.RemoveBuff(player, status);
            if (!r.Ok) _log?.Warn($"more-spells: {name} stayed on {player} after it struck: {r.Reason}");
        }
        catch (Exception ex) { _log?.Warn($"more-spells: {name} stayed on {player} after it struck: {ex.Message}"); }
    }

    private static async Task BrandAsync(EntityId target, Guid status, EntityId by)
    {
        try { await Abilities.ApplyBuff(target, status, null, by); }
        catch (Exception ex) { _log?.Warn($"more-spells: no strike on {target}: {ex.Message}"); }
    }

    /// <summary>A hit of a melee weapon, a shield or an arrow: by the game's item names, since the hit carries no melee or ranged class here.
    /// A staff, a wand and a spell's charge are magic: not a strike's to take.</summary>
    internal static bool IsWeaponOrArrow(ItemId item)
    {
        if (item.IsNone) return false;
        return IsWeaponOrArrowName(Items.Get(item)?.Name);
    }

    /// <summary><see cref="IsWeaponOrArrow"/> by the item's game name ("Weapon_T3_1H_Sword_01", "Ammo_T3_Arrow_Bronze_lvl17").</summary>
    internal static bool IsWeaponOrArrowName(string? name)
    {
        if (string.IsNullOrEmpty(name)) return false;
        if (name.Contains("_Spell_", StringComparison.OrdinalIgnoreCase)) return false;
        if (name.StartsWith("Weapon_", StringComparison.OrdinalIgnoreCase))
            return !name.Contains("Staff", StringComparison.OrdinalIgnoreCase) && !name.Contains("Wand", StringComparison.OrdinalIgnoreCase);
        if (name.StartsWith("Shield_", StringComparison.OrdinalIgnoreCase)) return true;
        return name.StartsWith("Ammo_", StringComparison.OrdinalIgnoreCase) && name.Contains("_Arrow_", StringComparison.OrdinalIgnoreCase);
    }
}
