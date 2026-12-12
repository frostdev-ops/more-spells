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
    internal sealed class Bindings
    {
        private uint _veil;
        private readonly Dictionary<uint, (Look Look, BlockHandle Status)> _byId = new();

        internal IEnumerable<Look> VisibleOn(EntityId who)
        {
            if (!PlayerStates.Available) yield break;
            if (_veil == 0) _veil = Blocks.Find("greater-invisibility-veil", "more-spells")?.Id ?? 0;
            if (_byId.Count < Looks.Length)
                foreach (var look in Looks)
                    if (Blocks.Find(look.Status, "more-spells") is BlockHandle<StatusBlock> status)
                        _byId[status.Id] = (look, status);

            var buffs = PlayerStates.BuffsOf(who);
            if (buffs.Any(b => b.Id == _veil)) yield break;
            foreach (var buff in buffs)
            {
                if (!_byId.TryGetValue(buff.Id, out var binding)) continue;
                if (binding.Look.Pool && Blocks.StatusOn(who, binding.Status)?.ShieldLeft is not > 0) continue;
                yield return binding.Look;
            }
        }
    }

    private static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(12);
    private static readonly VfxId Halo = VfxId.Named("more-spells", "spirit-halo");
    private readonly Dictionary<EntityId, SpiritGuardians> _orbits = new();
    private ulong _clock;
    private Bindings _bindings = new();
    private readonly Dictionary<(EntityId Entity, VfxId Effect), (VfxHandle Handle, long Renew)> _active = new();
    private readonly HashSet<(EntityId Entity, VfxId Effect)> _wanted = new();
    private readonly List<(EntityId Entity, VfxId Effect)> _remove = new();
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
            foreach (var orbit in _orbits.Values) orbit.Stop();
        }
        _orbits.Clear();
        _active.Clear();
        _bindings = new();
    }

    private void Stop((EntityId Entity, VfxId Effect) key)
    {
        if (_active.Remove(key, out var play)) Vfx.Stop(play.Handle, immediate: true);
        if (key.Effect == Halo && _orbits.Remove(key.Entity, out var orbit)) orbit.Stop();
    }

    private void Update(in TickInfo tick)
    {
        _clock += tick.ClockDelta;
        var now = Environment.TickCount64;
        try
        {
            if (_orbits.Count != 0 && Vfx.Available)
                foreach (var (entity, orbit) in _orbits)
                    if (!orbit.Advance(entity, _clock)) Stop((entity, Halo));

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
                    var key = (who, look.Effect);
                    if (!_wanted.Add(key)) continue;
                    if (_active.TryGetValue(key, out var old))
                    {
                        if (now < old.Renew) continue;
                        Stop(key);
                    }
                    // Finite plays bound the lifetime of a lost stop message. Re-attach periodically so
                    // players joining or coming into range also see existing ten-minute wards.
                    var handle = Vfx.PlayOn(look.Effect, who, look.Anchor, look.At, lifetime: Lifetime);
                    if (handle.IsNone) continue;
                    _active[key] = (handle, now + 11800);
                    if (look.Effect == Halo)
                    {
                        var orbit = new SpiritGuardians();
                        _orbits.Add(who, orbit);
                        orbit.Start(who, _clock, Lifetime);
                    }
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
