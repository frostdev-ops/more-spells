// SPDX-License-Identifier: MIT
using System.Numerics;
using Kiln;

namespace MoreSpells;

// The authoritative buff list covers both charge types, recasts and an ally receiving Bless.
// PlayOn attaches on the host and relays to nearby clients. Avoid also starting a second emitter
// via the status's whileApplied list on clients that render that path.
internal sealed class CharacterEffects(Logger log)
{
    internal sealed record Look(string Status, string Fx, float Height, Slot Anchor = Slot.Root, float Side = 0, bool Pool = false)
    {
        public VfxId Effect { get; } = VfxId.Named("more-spells", Fx);
        public Offset At { get; } = new(new Vector3(Side, Height, 0));
        /// <summary>Today's name of the look, which says how speed boosts rank; a new look keeps the one of what it replaces.</summary>
        public string Today { get; init; } = Fx;
        /// <summary>A recipe's tint and size, and what tells two plays of one piece apart.</summary>
        public VfxParams? Params { get; init; }
        public string Variant { get; init; } = "";
    }

    /// <summary>What is worn per status: today's look, or the recipe's pieces where the spell wears the new one (and both where the recipe
    /// keeps today's). A light stays beside the head; everything else is where tools/looks.py films it, a metre over the feet.</summary>
    internal static List<Look> Worn(LookData looks)
    {
        var list = new List<Look>();
        foreach (var look in Looks)
        {
            var spell = looks.Spells.Values.FirstOrDefault(s => s.Worn.ContainsKey(look.Status));
            if (spell == null || spell.Keep.Contains(look.Fx)) list.Add(look);
            if (spell == null) continue;
            var head = look.Anchor == Slot.Head;
            foreach (var part in spell.Worn[look.Status])
                list.Add(new Look(look.Status, "kit-" + part.Piece, (head ? look.Height : LookShow.WornHeight) + part.Up,
                    head ? Slot.Head : Slot.Root, head ? look.Side : 0, look.Pool)
                {
                    Today = look.Today,
                    Params = GameLookWorld.Params(part),
                    Variant = FormattableString.Invariant($"{part.Tint}/{part.Size}/{part.Speed}/{part.Brightness}/{part.Count}"),
                });
        }
        return list;
    }

    internal static readonly Look[] Looks =
    [
        new("spirit-guardians-aura", "spirit-halo", 0.09f),
        new("mage-armor-ward", "ward-mage", 1.05f),
        new("elemental-ward-resist", "ward-elements", 1.05f),
        new("false-life-ward", "ward-life", 1.05f, Pool: true),
        new("armor-of-agathys-frost", "ward-agathys", 1.05f, Pool: true),
        new("bless-blessing", "ward-bless", 1.92f),
        new("haste-quickened", "ward-haste", 0.38f),
        new("longstrider-stride", "ward-stride", 0.22f),
        new("feather-fall-ward", "ward-feather", 0.32f),
        new("fly-flight", "ward-flight", 1.10f),
        new("fly-landing", "ward-feather", 0.32f),
        new("light-orb", "light-orb-glow", 0.35f, Slot.Head, 0.45f),
        new("word-of-recall-channel", "field-recall", 0.14f),
        new("searing-strike-ready", "ember-hand", 0, Slot.HandR),
        new("thunder-strike-ready", "storm-hand", 0, Slot.HandR)
    ];

    // Resolve on the server tick once the blocks exist. Keep the choice of active looks independent
    // of rendering, including on dedicated servers where a client may join after a cast.
    internal sealed class Bindings(LookData? looks = null)
    {
        private uint _veil;
        private readonly Dictionary<uint, (List<Look> Looks, BlockHandle Status)> _byId = new();
        private readonly ILookup<string, Look> _worn = Worn(looks ?? LookData.Mine).ToLookup(l => l.Status);

        internal IEnumerable<Look> VisibleOn(EntityId who)
        {
            if (!PlayerStates.Available) yield break;
            if (_veil == 0) _veil = Blocks.Find("greater-invisibility-veil", "more-spells")?.Id ?? 0;
            if (_byId.Count < _worn.Count)
                foreach (var worn in _worn)
                    if (Blocks.Find(worn.Key, "more-spells") is BlockHandle<StatusBlock> status)
                        _byId[status.Id] = ([.. worn], status);

            var buffs = PlayerStates.BuffsOf(who);
            if (buffs.Any(b => b.Id == _veil)) yield break;
            // Stacking speed buffs should never stack three sets of lights at the boots.
            List<Look>? movement = null;
            var rank = 0;
            foreach (var buff in buffs)
            {
                if (!_byId.TryGetValue(buff.Id, out var binding) || binding.Looks.Count == 0) continue;
                var first = binding.Looks[0];
                if (MovementPriority(first.Today) > 0)
                {
                    if (MovementPriority(first.Today) > rank) (movement, rank) = (binding.Looks, MovementPriority(first.Today));
                    continue;
                }
                if (first.Pool && Blocks.StatusOn(who, binding.Status)?.ShieldLeft is not > 0) continue;
                foreach (var look in binding.Looks) yield return look;
            }
            if (movement != null)
                foreach (var look in movement) yield return look;
        }
    }

    internal static int MovementPriority(string fx) => fx switch
    {
        "ward-flight" => 4, "ward-feather" => 3, "ward-haste" => 2, "ward-stride" => 1, _ => 0
    };

    private static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(12);
    private Bindings _bindings = new();
    private readonly Dictionary<(EntityId Entity, VfxId Effect, string Variant), (VfxHandle Handle, long Renew)> _active = new();
    private readonly HashSet<(EntityId Entity, VfxId Effect, string Variant)> _wanted = new();
    private readonly List<(EntityId Entity, VfxId Effect, string Variant)> _remove = new();
    private long _next;
    private bool _warned;

    internal static void Register(Mod mod)
    {
        var fx = new CharacterEffects(mod.Context.Log);
        mod.Context.Tick.Pre += fx.Update;
        Events.On<ServerStoppingEvent>(_ => fx.Clear());
    }

    private void Clear()
    {
        if (Vfx.Available)
        {
            foreach (var play in _active.Values) Vfx.Stop(play.Handle, immediate: true);
        }
        _active.Clear();
        _bindings = new();
    }

    private void Stop((EntityId Entity, VfxId Effect, string Variant) key)
    {
        if (_active.Remove(key, out var play)) Vfx.Stop(play.Handle, immediate: true);
    }

    private void Update(in TickInfo tick)
    {
        var now = Environment.TickCount64;
        try
        {
            if (now < _next) return;
            _next = now + 125;
            if (!Players.Available || !PlayerStates.Available || !Vfx.Available)
            {
                if (_active.Count != 0) Clear();
                return;
            }
            _wanted.Clear();
            foreach (var player in Players.All)
            {
                if (player.IsDead || player.Entity.IsNone) continue;
                var who = player.Entity;
                foreach (var look in _bindings.VisibleOn(who))
                {
                    var key = (who, look.Effect, look.Variant);
                    if (!_wanted.Add(key)) continue;
                    if (_active.TryGetValue(key, out var old))
                    {
                        if (now < old.Renew) continue;
                        Stop(key);
                    }
                    // Finite plays bound the lifetime of a lost stop message. Re-attach periodically so
                    // players joining or coming into range also see existing ten-minute wards.
                    var handle = Vfx.PlayOn(look.Effect, who, look.Anchor, look.At, look.Params, Lifetime);
                    if (handle.IsNone) continue;
                    _active[key] = (handle, now + 11800);
                }
            }
            _remove.Clear();
            foreach (var key in _active.Keys)
                if (!_wanted.Contains(key)) _remove.Add(key);
            foreach (var key in _remove) Stop(key);
        }
        catch (Exception e)
        {
            _next = now + 1000;
            if (!_warned) log.Warn($"more-spells: could not update the character effects: {e.Message}");
            _warned = true;
        }
    }
}
