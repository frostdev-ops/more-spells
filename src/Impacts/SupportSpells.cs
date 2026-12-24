// SPDX-License-Identifier: MIT
// What the abjuration, healing and martial spells do that blocks can't say. Their blocks name the natives with "run".
//
// A native runs inside the effect program. GroveCast remembers the perk on the zone. Other natives post a SupportActionEvent
// and the handlers below do the work on the tick thread. The handlers are static, so the mod must register this class once:
//     SupportSpells.Register(this);   // in MoreSpellsMod.OnLoad
// Kiln drops the subscriptions and the Shelter holds when the mod unloads; Register starts from empty state again.
//
// Greater Invisibility and Hunter's Mark are the two spells that still need code of their own (the hold on enemy aim; who marked what).
// The two Strikes need none: their "ready" status runs its hit itself (blocks/martial.json, onHitDealt).
//
// The Eternals' signatures: each Eternal's fifth enhancement (blocks, "perks") grants this mod's attribute "support-signature" the number of its
// spell. Most signatures cast a separate ability. Hunter's Mark pays stamina from the mark. Healing Grove and Warding Circle (0.3.0) check the
// perk once inside their Eternal's delivery and cleanse on the same zone ticks as the heal or the shield. Resurrection (0.3.0) reads it inside
// its own cast (Resurrection.cs).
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
    /// <summary>An Eternal of this mod was released: its signature is due if the attribute read its number.</summary>
    Cast,
    /// <summary>A Healing Grove tick healed someone: add what the caster's Intelligence, staff and healing bonus give
    /// (<see cref="SupportSpells.GroveExtra"/>).</summary>
    GroveHeal,
    /// <summary>A healing spell healed someone: add what the caster's staff and healing bonus give (<see cref="SupportSpells.SpellExtra"/>).</summary>
    SpellHeal,
}

/// <summary>A native or a spell event posts this for the tick thread to handle.</summary>
/// <param name="Action">What was asked.</param>
/// <param name="Who">The caster, or whoever has the status.</param>
/// <param name="Other">The target, for a mark or a heal; none otherwise.</param>
/// <param name="Item">The spell's item id, for a cast; 0 otherwise.</param>
/// <param name="Signature">For a cast: the caster's <c>more-spells:support-signature</c> at the release, read then so a spell swapped a step
/// later can't change it; 0 otherwise.</param>
/// <param name="Heal">For a spell's heal: the health its block gave; 0 otherwise.</param>
public sealed class SupportActionEvent(SupportAction Action, EntityId Who, EntityId Other, uint Item = 0, double Signature = 0, int Heal = 0) : KilnEvent
{
    /// <summary>What was asked.</summary>
    public SupportAction Action { get; } = Action;
    /// <summary>The caster, or whoever has the status.</summary>
    public EntityId Who { get; } = Who;
    /// <summary>The target of a mark or of a heal.</summary>
    public EntityId Other { get; } = Other;
    /// <summary>The spell's item id, for a cast.</summary>
    public uint Item { get; } = Item;
    /// <summary>The caster's signature attribute at the release, for a cast.</summary>
    public double Signature { get; } = Signature;
    /// <summary>The health the spell's block gave, for a heal.</summary>
    public int Heal { get; } = Heal;
}

/// <summary>The natives and the handlers of Greater Invisibility and Hunter's Mark, and the Eternals' signatures.</summary>
public static class SupportSpells
{
    private const string Mod = "more-spells";

    /// <summary>How long a mark lasts: the seconds of the status "hunters-mark-mark", which this must equal.</summary>
    public const int MarkSeconds = 30;
    /// <summary>Mana a kill of a marked creature gives back to whoever marked it.</summary>
    public const int MarkRefund = 10;
    /// <summary>Stamina Eternal Hunter's Mark's Quarry gives back too: the number in the perk's text (blocks/martial.json).</summary>
    public const int QuarryStamina = 20;
    /// <summary>From an Eternal Hunter's Mark's cast to its bolt landing, at most this many ms: a mark it makes later is a plain mark.</summary>
    private const long QuarryWindowMs = 6000;

    /// <summary>The key of the mod attribute the signature perks grant, as Kiln writes it: <c>more-spells:support-signature</c>.</summary>
    public const string SignatureKey = Mod + ":support-signature";
    internal const int BalmCode = 9;
    /// <summary>Warding Circle's Hallowed Ground and Resurrection's Mass Revival (0.3.0): read in their own deliveries, like Balm.</summary>
    internal const int HallowCode = 15, MassRevivalCode = 16;
    /// <summary>The GUID Kiln makes of <see cref="SignatureKey"/>: what the blocks' <c>modifies</c> name (the lint schema of 0.2.0-dev.32.37 takes no
    /// <c>mod:name</c> key there, and takes a GUID). A test holds the two together.</summary>
    public static readonly Guid SignatureGuid = new("0c7b5b67-faa3-5138-b8f3-2ea12fd7d75f");

    /// <summary>One Eternal's signature: the number its perk grants, the spell it belongs to and the ability that does the extra (null: code).</summary>
    /// <param name="Code">The number the perk's <c>modifies</c> carries.</param>
    /// <param name="Spell">The spell's block name; its Eternal is the spell's <c>-eternal</c> twin.</param>
    /// <param name="Perk">The perk's block name.</param>
    /// <param name="Ability">The ability block cast with the Eternal, or null for Hunter's Mark and Healing Grove.</param>
    public sealed record Signature(int Code, string Spell, string Perk, string? Ability);

    /// <summary>All sixteen. The code of a spell is the number in its perk's comment in the blocks; change them together. Sunburst (14) is an
    /// evocation spell: since 0.3.0 its burns are an aura's, which a perk's onHit can't see, so its Healing Light is a signature too. Warding
    /// Circle (15) and Resurrection (16) came in 0.3.0.</summary>
    public static readonly IReadOnlyList<Signature> Signatures =
    [
        new(1, "mage-armor", "mage-armor-bulwark", "mage-armor-bulwark-cast"),
        new(2, "elemental-ward", "elemental-ward-siphon", "elemental-ward-siphon-cast"),
        new(3, "lesser-restoration", "lesser-restoration-purity", "lesser-restoration-purity-cast"),
        new(4, "greater-invisibility", "greater-invisibility-ambush", "greater-invisibility-ambush-cast"),
        new(5, "spirit-guardians", "spirit-guardians-grace", "spirit-guardians-grace-cast"),
        new(6, "healing-word", "healing-word-safeguard", "healing-word-safeguard-cast"),
        new(7, "mass-healing-word", "mass-healing-word-quickening", "mass-healing-word-quickening-cast"),
        new(8, "mass-cure-wounds", "mass-cure-wounds-purge", "mass-cure-wounds-purge-cast"),
        new(BalmCode, "healing-grove", "healing-grove-balm", null),
        new(10, "bless", "bless-fortune", "bless-fortune-cast"),
        new(11, "hunters-mark", "hunters-mark-quarry", null),
        new(12, "searing-strike", "searing-strike-spread", "searing-strike-spread-cast"),
        new(13, "thunder-strike", "thunder-strike-arc", "thunder-strike-arc-cast"),
        new(14, "sunburst", "sunburst-healing-light", "sunburst-healing-light-cast"),
        new(HallowCode, "warding-circle", "warding-circle-hallowed-ground", null),
        new(MassRevivalCode, "resurrection", "resurrection-mass-revival", null),
    ];

    /// <summary>Healing Grove's heal a second before the caster's Intelligence: the "heal" of its zone's effect (blocks/healing.json).</summary>
    public const int GroveHealBase = 16;
    /// <summary>Healing Grove gives 1 more health a second for every this many points of its caster's Intelligence...</summary>
    public const int GrovePointsPerHealth = 5;
    /// <summary>...and at most this many more (from 120 Intelligence: 40 a second in all, before the caster's staff and
    /// healing bonus). The spell's texts say both.</summary>
    public const int GroveBonusMost = 24;

    /// <summary>The health a Healing Grove tick adds to its own heal for a caster with <paramref name="intelligence"/> points: 1 for every
    /// <see cref="GrovePointsPerHealth"/>, at most <see cref="GroveBonusMost"/>. 0 without Intelligence (or when it can't be read).</summary>
    public static int GroveBonus(double intelligence) =>
        intelligence >= GrovePointsPerHealth ? (int)Math.Min(GroveBonusMost, Math.Floor(intelligence / GrovePointsPerHealth)) : 0;

    /// <summary>Healing Word's heal: the "heal" of its effect (blocks/healing.json), as for the two below.</summary>
    public const int WordHeal = 60;
    /// <summary>Mass Healing Word's heal.</summary>
    public const int MassWordHeal = 90;
    /// <summary>Mass Cure Wounds' heal.</summary>
    public const int MassCureHeal = 180;
    private const int HealingBonusMost = 1_000_000;

    /// <summary>The health a caster's healing bonus adds to a heal of <paramref name="heal"/>. The game multiplies the heals of its own
    /// spells by <paramref name="healing"/>, the caster's HealingMod (1.15 with one level of the Healer skill; gear adds to it). A block's
    /// "heal" changes the health directly and reads nothing of the caster, so the mod adds the difference. 0 without a bonus (or when it
    /// can't be read).</summary>
    public static int HealingBonus(double healing, int heal) =>
        healing > 1 && heal > 0 ? (int)Math.Min(HealingBonusMost, Math.Round(heal * (healing - 1), MidpointRounding.AwayFromZero)) : 0;

    /// <summary>Healing Grove ticks twelve times, so each tick takes this part of the staff's power: a quarter. The texts say so.</summary>
    public const int GroveStaffPart = 4;

    /// <summary>What the caster adds to a healing spell's own heal. The staff's power counts once, as it does in the hit of a damage spell
    /// (since 0.3.5); the healing bonus counts on both.</summary>
    /// <param name="heal">The block's "heal", which is already given.</param>
    /// <param name="staff">The power of the caster's staff (<see cref="StaffPowerOf"/>).</param>
    /// <param name="healing">The caster's HealingMod.</param>
    public static int SpellExtra(int heal, int staff, double healing) => staff + HealingBonus(healing, heal + staff);

    /// <summary>What the caster adds to a second of Healing Grove: <see cref="GroveBonus"/>, a quarter of the staff's power (rounded down) and
    /// the healing bonus on all of it.</summary>
    public static int GroveExtra(double intelligence, int staff, double healing)
    {
        var bonus = GroveBonus(intelligence) + staff / GroveStaffPart;
        return bonus + HealingBonus(healing, GroveHealBase + bonus);
    }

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
        Subscribe<PlayerLeftEvent>(OnLeft);
        DefineSignature();
        BuildEternals();
        mod.Context.Scheduler.Post(SubscribeCasts);   // SpellEvents subscribes on the tick thread (not OnLoad's thread in a client)
        VeilPlayersStillVeiled();
    }

    private static void Subscribe<T>(Action<T> handler) where T : KilnEvent
    {
        try { Subscriptions.Add(Events.On(handler)); }
        catch (KilnUnavailableException ex) { _log?.Warn($"more-spells: {typeof(T).Name} is not available here: {ex.Message}"); }
    }

    // Last of every OnCast handler (lowest priority), so a release another mod cancels (a cooldown, a refusal) is seen as cancelled.
    private static void SubscribeCasts()
    {
        if (_signature is null) return;
        try { Subscriptions.Add(SpellEvents.OnCast(OnSpellCast, int.MinValue)); }
        catch (Exception ex) when (ex is KilnUnavailableException or InvalidOperationException) { _log?.Warn($"more-spells: the Eternals' signatures are off, spell casts are not seen here: {ex.Message}"); }
    }

    private static void Clear()
    {
        foreach (var hold in Veils.Values) hold.Dispose();
        Veils.Clear();
        Marks.Clear();
        Quarry.Clear();
        Unsigned.Clear();
        Staffs.Clear();
        Handles.Clear();
        _eternals = null;
        _retryAt = 0;
    }

    // -------------------------------------------------------------------------------------------------- natives -----

    // Read the enhancement once per delivery. Swapping spells after release cannot add or remove Balm during the grove.
    [ImpactNative("GroveCast")]
    public static bool GroveCast(in NativeContext ctx, EntityId caster) =>
        RememberBalm(ctx.ImpactId, caster, SignatureOf(caster), Environment.TickCount64);

    internal static bool RememberBalm(uint zone, EntityId caster, double signature, long now) =>
        GreaterEvocation.RememberZone(zone, caster, InForce(signature, BalmCode), now);

    // Warding Circle's the same way: Hallowed Ground stays with the circle it was cast with (its 16 s are inside the zone memory's 22).
    [ImpactNative("WardCircleCast")]
    public static bool WardCircleCast(in NativeContext ctx, EntityId caster) =>
        RememberHallow(ctx.ImpactId, caster, SignatureOf(caster), Environment.TickCount64);

    internal static bool RememberHallow(uint zone, EntityId caster, double signature, long now) =>
        GreaterEvocation.RememberZone(zone, caster, InForce(signature, HallowCode), now);

    /// <summary>The caster's signature attribute now: 0 for none, when it can't be read, or with the attribute undefined. Any thread.</summary>
    internal static double SignatureOf(EntityId caster) => caster.IsNone ? 0 : _signature?.Get(caster) ?? 0;

    /// <summary>Healing Word on <paramref name="target"/>: its own heal always goes on (true); what the caster's staff and healing bonus give is
    /// added on the tick thread, where they can be read.</summary>
    [ImpactNative("WordHeal")]
    public static bool WordHealed(EntityId caster, EntityId target) => Healed(caster, target, WordHeal);

    /// <summary>Mass Healing Word on <paramref name="target"/>, as <see cref="WordHealed"/>.</summary>
    [ImpactNative("MassWordHeal")]
    public static bool MassWordHealed(EntityId caster, EntityId target) => Healed(caster, target, MassWordHeal);

    /// <summary>Mass Cure Wounds on <paramref name="target"/>, as <see cref="WordHealed"/>.</summary>
    [ImpactNative("MassCureHeal")]
    public static bool MassCureHealed(EntityId caster, EntityId target) => Healed(caster, target, MassCureHeal);

    private static bool Healed(EntityId caster, EntityId target, int heal)
    {
        if (!caster.IsNone && !target.IsNone) Events.Enqueue(new SupportActionEvent(SupportAction.SpellHeal, caster, target, Heal: heal));
        return true;
    }

    /// <summary>A Healing Grove tick on <paramref name="target"/>: its own heal always goes on (true); what the caster's Intelligence, staff and
    /// healing bonus give is added on the tick thread, where they can be read.</summary>
    [ImpactNative("GroveHeal")]
    public static bool GroveHealTick(EntityId caster, EntityId target)
    {
        if (!caster.IsNone && !target.IsNone) Events.Enqueue(new SupportActionEvent(SupportAction.GroveHeal, caster, target));
        return true;
    }

    /// <summary>The "greater-invisibility-veil" status began; its owner is the target.</summary>
    [ImpactNative("GreaterInvisibilityOn")]
    public static bool GreaterInvisibilityOn(EntityId target) => Post(SupportAction.InvisibleOn, target, EntityId.None);

    /// <summary>The "greater-invisibility-veil" status ended: its seconds ran out, or it was taken off.</summary>
    [ImpactNative("GreaterInvisibilityOff")]
    public static bool GreaterInvisibilityOff(EntityId target) => Post(SupportAction.InvisibleOff, target, EntityId.None);

    /// <summary>Hunter's Mark struck something. A thing takes no mark; a creature does whether or not there is a caster to pay back.</summary>
    [ImpactNative("HuntersMarkApply")]
    public static bool HuntersMarkApply(in NativeContext ctx, EntityId caster, EntityId target)
    {
        if (!Foes.AFoe(ctx, caster, target)) return false;
        if (!target.IsNone) Post(SupportAction.Marked, caster, target);
        return true;
    }

    private static bool Post(SupportAction action, EntityId who, EntityId other)
    {
        if (who.IsNone) return false;
        Events.Enqueue(new SupportActionEvent(action, who, other));
        return true;
    }

    // ----------------------------------------------------------------------------------------------- spell casts -----
    // A job thread, inside the server world's step: read, decide, post. A cast that is no Eternal of ours costs one dictionary read and
    // allocates nothing (every spell of every mod comes by here, channels once per tick).
    //
    // Only a player's release counts, only the first release of a cast's sequence (EventIndex 0, or -1 when unknown: none of these sixteen
    // releases more than once, and a second signature would only refill or restart what the first gave), and never one that launches nothing
    // (cancelled by any handler before this one, which runs last). The ammo spells' items are not in the map, so they never cast a signature.
    // The attribute is read here, at the release: the perk follows the selected spell, so a swap after the release can't move it.

    // item id (the Eternal's) -> its signature; built on the tick thread, then only read. Null until it is built.
    private static volatile Dictionary<uint, Signature>? _eternals;
    // while the map can't be built (the blocks are not in): no release is posted before this time (TickCount64 ms; written on the tick thread)
    private static long _retryAt;

    private static void OnSpellCast(ref SpellCastEvent e)
    {
        var caster = e.Caster;
        if (!caster.IsPlayer || e.IsCanceled || e.EventIndex > 0) return;
        var item = e.Spell.Value;
        var map = _eternals;
        if (map is null)
        {
            // not built yet: the tick thread builds it with this cast; after a failed build, wait a while before asking again
            if (Environment.TickCount64 < Volatile.Read(ref _retryAt)) return;
        }
        else if (!map.ContainsKey(item)) return;
        if (_signature is not { } attribute) return;
        Events.Enqueue(new SupportActionEvent(SupportAction.Cast, caster, EntityId.None, item, attribute.Get(caster)));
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
    private sealed record Mark(EntityId Caster, long Until, bool Signed);
    private static readonly Dictionary<EntityId, Mark> Marks = new();
    // who cast an Eternal Hunter's Mark with its signature: how many of those bolts may still land, until when. Each mark they make in that
    // time takes one and is a signed one (two bolts in flight: two signed marks).
    private sealed record Pending(int Bolts, long Until);
    private static readonly Dictionary<EntityId, Pending> Quarry = new();
    private static readonly HashSet<(EntityId Player, int Code)> Unsigned = new();

    private static void OnAction(SupportActionEvent e)
    {
        try
        {
            switch (e.Action)
            {
                case SupportAction.InvisibleOn: Veil(e.Who, true); break;
                case SupportAction.InvisibleOff: Veil(e.Who, false); break;
                case SupportAction.Marked: Remember(e.Who, e.Other); break;
                case SupportAction.Cast: Cast(e.Who, e.Item, e.Signature); break;
                case SupportAction.GroveHeal: GroveBonusHeal(e.Who, e.Other); break;
                case SupportAction.SpellHeal: AddHeal(e.Other, SpellExtra(e.Heal, StaffPowerOf(e.Who), HealingOf(e.Who))); break;
            }
        }
        catch (Exception ex)
        {
            _log?.Warn($"more-spells: {e.Action} for {e.Who}: {ex.Message}");
        }
    }

    // Healing Grove's bonuses: the caster's Intelligence and staff now, and their healing bonus on the tick's whole heal.
    private static void GroveBonusHeal(EntityId caster, EntityId target) => AddHeal(target,
        GroveExtra(AttributeValues.Read(caster, GameAttributes.Intelligence)?.Value ?? 0, StaffPowerOf(caster), HealingOf(caster)));

    // The power a caster's staff had when it was last seen, and when: a grove goes on for 12 s, and its caster may take a sword in
    // that time. Gone with the player (Forget).
    private static readonly Dictionary<EntityId, (int Power, long At)> Staffs = new();
    private const long StaffMemoryMs = 15_000;
    private static bool _staffSaid;

    /// <summary>Tick thread. The power of the caster's staff, the damage its tooltip shows at its level: the staff in hand, else the one in
    /// their ranged slot, else the one seen up to 15 s ago, else 0 (no staff, no player, or it can't be read here).</summary>
    internal static int StaffPowerOf(EntityId caster)
    {
        if (!caster.IsPlayer) return 0;
        var now = Now;
        try
        {
            if ((PowerOf(Items.Held(caster)) ?? PowerOf(Items.Equipped(caster, EquipmentSlot.RangedWeapon))) is { } power)
            {
                Staffs[caster] = (power, now);
                return power;
            }
        }
        catch (KilnUnavailableException ex)
        {
            if (!_staffSaid) _log?.Warn($"more-spells: heals don't grow with the staff, it can't be read here: {ex.Message}");
            _staffSaid = true;
        }
        return Staffs.TryGetValue(caster, out var last) && now - last.At <= StaffMemoryMs ? last.Power : 0;
    }

    // The power of a staff at its own level; null: not a staff.
    private static int? PowerOf(ItemInstanceRef item)
    {
        if (item.IsNone || Content.Items.Get(item.Item) is not { } entry) return null;
        if (entry.Get("equipment.primaryAnimationSet").Name is not { } set || !set.Equals("Staff", StringComparison.OrdinalIgnoreCase)) return null;
        if (Content.Gear(entry) is not { HasDamage: true } gear) return null;
        return gear.PowerAt(Math.Max(1, Items.GearOf(item)?.Level ?? gear.Level));
    }

    // The caster's healing multiplier now: 1 (no bonus) when they are gone or the attributes can't be read here.
    private static double HealingOf(EntityId caster) => AttributeValues.Read(caster, GameAttributes.HealingMod)?.Value ?? 1;

    // Never on someone who died since the spell's own heal: a heal would raise them.
    private static void AddHeal(EntityId target, int health)
    {
        if (health > 0 && Combat.GetHealth(target) is { Dead: false }) Combat.Heal(target, health);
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

    // Hunter's Mark: who marked what, until the status ends; and whether the mark came from an Eternal's signed cast.
    private static void Remember(EntityId caster, EntityId target)
    {
        var now = Now;
        if (Marks.Count > 64)
        {
            foreach (var stale in Marks.Where(m => m.Value.Until < now).Select(m => m.Key).ToList()) Marks.Remove(stale);
        }
        var signed = false;
        if (Quarry.TryGetValue(caster, out var pending))
        {
            signed = pending.Until >= now;
            if (!signed || pending.Bolts <= 1) Quarry.Remove(caster);
            else Quarry[caster] = pending with { Bolts = pending.Bolts - 1 };
        }
        Marks[target] = new Mark(caster, now + MarkSeconds * 1000L, signed);
    }

    /// <summary>A death. A marked creature: the one who marked it gets <see cref="MarkRefund"/> mana, once (the mark is taken out
    /// first), and <see cref="QuarryStamina"/> stamina when the mark was a signed one. A player: their veil and what is kept for them go.</summary>
    private static void OnDeath(EntityDeathEvent e)
    {
        try
        {
            if (e.IsPlayer) { Forget(e.Victim, leaving: false); return; }
            if (!Marks.Remove(e.Victim, out var mark) || mark.Until < Now) return;
            if (!Players.IsPlayer(mark.Caster)) return;
            if (!Abilities.Attributes.Add(mark.Caster, AbilityResource.Mana, MarkRefund))
                _log?.Warn($"more-spells: no mana back for {mark.Caster}: it has no mana");
            if (mark.Signed && !Abilities.Attributes.Add(mark.Caster, AbilityResource.Stamina, QuarryStamina))
                _log?.Warn($"more-spells: no stamina back for {mark.Caster}: it has no stamina");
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
        Quarry.Remove(player);
        Staffs.Remove(player);
        Unsigned.RemoveWhere(k => k.Player == player);
        if (leaving)
            foreach (var key in Marks.Where(m => m.Value.Caster == player).Select(m => m.Key).ToList()) Marks.Remove(key);
    }

    // ------------------------------------------------------------------------------------------ the signatures -----

    private static volatile ModAttribute? _signature;

    // The attribute the signature perks grant. A data file is read before this runs and names it by its key, so the ids agree.
    private static void DefineSignature()
    {
        try
        {
            _signature = Attributes.Define("support-signature", new ModAttributeOptions
            {
                DisplayName = "Eternal signature",
                Description = "Which Eternal spell's last enhancement is in force (More Spells' own mark; it is not a stat).",
                Shown = false,
                Replicated = false,
            });
        }
        catch (Exception ex) when (ex is KilnUnavailableException or ArgumentException or InvalidOperationException)
        {
            _signature = null;
            _log?.Warn($"more-spells: the Eternals' signatures are off, the mod attribute could not be defined: {ex.Message}");
        }
    }

    // Only signatures which need a separate release handler belong in the map. Balm, Hallowed Ground and Mass Revival run in their own
    // spell's delivery.
    private static Dictionary<uint, Signature>? BuildEternals()
    {
        var map = new Dictionary<uint, Signature>();
        int missing = 0;
        foreach (var s in Signatures)
        {
            if (s.Code is BalmCode or HallowCode or MassRevivalCode) continue;
            if (Blocks.Find(s.Spell, Mod) is SpellHandle { Eternal: { } twin }) map[twin.Id] = s;
            else missing++;
        }
        if (map.Count == 0)
        {
            Volatile.Write(ref _retryAt, Environment.TickCount64 + 5000);
            return null;
        }
        if (missing != 0) _log?.Warn($"more-spells: {missing} Eternals have no item, their signatures are off");
        return _eternals = map;
    }

    /// <summary>Whether a signature attribute of <paramref name="value"/> puts <paramref name="code"/>'s perk in force: exactly its number. The
    /// perk is the spell's last enhancement: it counts while the Eternal is the selected spell and its owner has unlocked it. Any other value
    /// (none, another Eternal's, two at once while a swap settles) is no signature: it fails closed.</summary>
    internal static bool InForce(double value, int code) => Math.Abs(value - code) < 0.25;

    // An Eternal of ours was released. If its last enhancement was in force at the release it does its extra: casts the signature ability (its
    // block, "<spell>-<perk>-cast", costs nothing and waits for nothing), or, for Hunter's Mark, notes that its bolt's mark pays stamina too.
    private static void Cast(EntityId caster, uint item, double value)
    {
        var map = _eternals ?? BuildEternals();
        if (map is null || !map.TryGetValue(item, out var sig) || !Players.IsPlayer(caster)) return;
        var now = Now;
        if (!InForce(value, sig.Code))
        {
            // the perk is locked, or the game did not grant the attribute: say so once per player and spell, so a lab can tell which
            if (Unsigned.Add((caster, sig.Code)))
                _log?.Info($"more-spells: {caster} cast the Eternal {sig.Spell} without its last enhancement ({sig.Perk}) in force (the attribute read {value}): no signature");
            return;
        }
        if (sig.Ability is null)
        {
            var bolts = Quarry.TryGetValue(caster, out var pending) && pending.Until >= now ? pending.Bolts : 0;
            Quarry[caster] = new Pending(Math.Min(bolts + 1, 8), now + QuarryWindowMs);
            return;
        }
        var result = Abilities.Cast(caster, $"{Mod}:{sig.Ability}");
        if (!result.Ok) _log?.Warn($"more-spells: the signature of {sig.Spell} ({sig.Ability}) for {caster}: {result.Reason}");
    }
}
