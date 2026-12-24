// SPDX-License-Identifier: MIT
// The show in the game: the server's side. It hears SpellEvents (they only run in a server world: a dedicated server, a hosted world, single
// player; a joined player's game never), feeds LookShow on the tick thread and plays its pieces with Vfx, which Kiln relays to the players
// near each one and plays once on a host. What blocks carry, the game itself sends; the show never plays those, so nothing is seen twice.
//
// Camera and screen are each player's own: the server sends a note (more-spells:looks) and LookKick shows it there.
//
// Register on both sides from the mod's OnLoad, after OrbitalShow (which owns the camera and screen): LookGame.Register(this);
using System.Numerics;
using Kiln;

namespace MoreSpells;

/// <summary>Server to a player near: <see cref="Spell"/>'s kick, this strong (1 to 255 of 255).</summary>
internal sealed record LookNote(string Spell, byte Near) : INetMessage<LookNote>
{
    public void Encode(NetWriter w) => w.String(Spell).Byte(Near);
    public static LookNote Decode(ref NetReader r) => new(r.String(), r.Byte());
}

internal sealed class GameLookWorld(Logger log, LookData data, NetChannel? channel) : ILookWorld
{
    private readonly HashSet<string> _known = [], _said = [];

    public WorldPosition? Feet(EntityId who)
    {
        try { return who.IsNone ? null : World.Position(who); }
        catch (Exception ex) when (Expected(ex)) { return null; }
    }

    public bool Here(EntityId caster)
    {
        try { return Players.IsPlayer(caster) && Players.Find(caster) is { IsDead: false }; }
        catch (Exception ex) when (Expected(ex)) { return false; }
    }

    public bool HasLife(EntityId caster, EntityId struck)
    {
        try { return Foes.HasLife(caster, struck); }
        catch (Exception ex) when (Expected(ex)) { return false; }
    }

    public float? Facing(EntityId who)
    {
        try { return World.Transform(who) is { } t ? LookShow.Heading(Vector3.Transform(Vector3.UnitZ, t.Rotation)) : null; }
        catch (Exception ex) when (Expected(ex)) { return null; }
    }

    public WorldPosition? Aim(EntityId caster, float range, bool through)
    {
        try { return (through ? Players.GroundAimPoint(caster, range) : Players.AimPoint(caster, range))?.Position; }
        catch (Exception ex) when (Expected(ex)) { return null; }
    }

    public IReadOnlyList<EntityId> Called(EntityId caster, string spell)
    {
        try { return Summons.Of(caster, $"more-spells:{spell}"); }
        catch (Exception ex) when (Expected(ex)) { return []; }
    }

    public (WorldPosition From, Vector3 Way)? View(EntityId caster)
    {
        try { return LongAim.ViewOf(caster); }
        catch (Exception ex) when (Expected(ex)) { return null; }
    }

    public bool Ground(WorldPosition from, float down, out WorldPosition? ground)
    {
        ground = null;
        try
        {
            var ray = Queries.GroundBelow(from, down);
            if (!ray.Ok && ray.Reason == "BudgetExceeded") return false;
            ground = GroundRim.Surface(ray);
        }
        catch (Exception ex) when (Expected(ex)) { }
        return true;
    }

    public void Play(LookPart part, WorldPosition at, Quaternion turn, float scale, TimeSpan? lifetime)
    {
        if (!Known(part.Piece)) return;
        try { if (Vfx.Available) Vfx.PlayAt(Id(part.Piece), at, turn, scale, Params(part), lifetime, part.Radius); }
        catch (Exception ex) when (Expected(ex)) { Say(part.Piece, ex.Message); }
    }

    public void PlayOn(LookPart part, EntityId on, Slot slot, float height, TimeSpan lifetime)
    {
        if (!Known(part.Piece)) return;
        try { if (Vfx.Available) Vfx.PlayOn(Id(part.Piece), on, slot, new Offset(new Vector3(0, height, 0)), Params(part), lifetime, part.Radius); }
        catch (Exception ex) when (Expected(ex)) { Say(part.Piece, ex.Message); }
    }

    public ILookPiece? Hold(LookPart part, WorldPosition at, Quaternion turn, float scale, TimeSpan lifetime)
    {
        if (!Known(part.Piece)) return null;
        try
        {
            if (!Vfx.Available) return null;
            var handle = Vfx.PlayAt(Id(part.Piece), at, turn, scale, Params(part), lifetime, part.Radius);
            return handle.IsNone ? null : new Piece(handle);
        }
        catch (Exception ex) when (Expected(ex)) { Say(part.Piece, ex.Message); return null; }
    }

    public (uint Sequence, long Started)? ActionOf(EntityId who)
    {
        try { return Abilities.SequenceOf(who) is { } s ? (s.Sequence, s.TriggerTime) : null; }
        catch (Exception ex) when (Expected(ex)) { return null; }
    }

    // Where the game can't move an effect it stays where it was put; it still stops when it is told to.
    private sealed class Piece(VfxHandle handle) : ILookPiece
    {
        public bool Move(WorldPosition at, Quaternion turn)
        {
            try { return Vfx.MoveAvailable && Vfx.Move(handle, at, turn) != VfxMoveResult.Unavailable; }
            catch (Exception ex) when (Expected(ex)) { return false; }
        }

        public void Stop()
        {
            try { Vfx.Stop(handle); }
            catch (Exception ex) when (Expected(ex)) { }
        }
    }

    public void Kick(LookSpell spell, WorldPosition at)
    {
        if (!data.Classes.TryGetValue(spell.Class, out var cls)) return;
        try
        {
            foreach (var p in Players.All)
            {
                if (!p.InGame || p.IsDead || Players.PositionOf(p.Entity) is not { } feet) continue;
                var near = (byte)Math.Round(255 * cls.Share(feet.DistanceTo(at)));
                if (near == 0) continue;
                var note = new LookNote(spell.Name, near);
                if (Game.IsHostPlayer(p.Entity)) Client.Post(() => LookKick.Hear(note));   // the host's own game: same process
                else channel?.SendTo(p.Entity, note);
            }
        }
        catch (Exception ex) { Say("kick", ex.Message); }
    }

    internal static VfxId Id(string piece) => VfxId.Named("more-spells", "kit-" + piece);

    internal static VfxParams? Params(LookPart part)
    {
        var p = new VfxParams();
        var any = false;
        if (Hex(part.Tint) is { } tint) { p.Set("color", tint); any = true; }
        if (part.Size is { } size) { p.Set("size", size); any = true; }
        if (part.Speed is { } speed) { p.Set("speed", speed); any = true; }
        if (part.Brightness is { } brightness) { p.Set("brightness", brightness); any = true; }
        if (part.Count is { } count) { p.Set("count", count); any = true; }
        return any ? p : null;
    }

    internal static Color? Hex(string? color) => color is ['#', .. var hex] && hex.Length == 6 && uint.TryParse(hex, System.Globalization.NumberStyles.HexNumber, null, out var rgb)
        ? new Color((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb) : null;

    /// <summary>A piece the mod doesn't have is left out, with one line in the log; the spell goes on.</summary>
    private bool Known(string piece)
    {
        if (_known.Contains(piece)) return true;
        try
        {
            if (Blocks.Find("kit-" + piece, "more-spells") == null) { Say(piece, "no such effect"); return false; }
        }
        catch (Exception ex) when (Expected(ex)) { return true; }   // can't tell: let the play itself answer
        _known.Add(piece);
        return true;
    }

    private void Say(string what, string why)
    {
        if (_said.Add(what)) log.Warn($"more-spells: {what} of a spell's look is left out: {why}");
    }

    private static bool Expected(Exception ex) => ex is KilnUnavailableException or InvalidOperationException or ArgumentException or NotSupportedException;
}

public static class LookGame
{
    internal const string Channel = "more-spells:looks";

    /// <summary>The one queue of a spell's late things, looks and (once they share it) sounds.</summary>
    private static LookShow? _show;
    private static LookData _data = LookData.None;
    private static NetChannel? _channel;
    private static Logger? _log;
    private static Scheduler? _scheduler;
    private static readonly List<IDisposable> Subscriptions = [];
    private static readonly HashSet<string> Said = [];   // one log line for each cause

    /// <summary>The running show, for code that moves its own pieces (the meteors) or ends a spell itself (Resurrection).</summary>
    internal static LookShow? Show => _show;
    /// <summary>The look <paramref name="spell"/> wears now; null: it is off the list and keeps today's.</summary>
    internal static LookSpell? Spell(string spell) => LookData.Mine.Spells.GetValueOrDefault(spell);

    /// <summary>Call once from the mod's OnLoad (both sides): <c>LookGame.Register(this);</c> A second call replaces the first.</summary>
    public static void Register(Mod mod)
    {
        _log = mod.Context.Log;
        _scheduler = mod.Context.Scheduler;
        foreach (var s in Subscriptions) s.Dispose();
        Subscriptions.Clear();
        _show?.Clear();
        _data = LookData.Mine;
        if (LookData.Failure is { } failure) _log.Warn($"more-spells: the spells' shows are left out: {failure}");
        try { _channel?.Dispose(); }
        catch (Exception ex) { _log.Info($"more-spells: the old looks channel: {ex.Message}"); }
        _channel = null;
        try
        {
            _channel = Network.Channel(Channel, "1", required: false).Register<LookNote>((m, _) => LookKick.Hear(m), NetDirection.ToClient);
        }
        catch (Exception ex) when (ex is KilnUnavailableException or InvalidOperationException or NotSupportedException or ArgumentException)
        {
            _log.Info($"more-spells: players joined to this game see spells without their kick ({Channel}: {ex.Message})");
        }
        // the sounds' queue of late things, and their word on where a zone appeared (SpellSounds.SoundZone calls Zone)
        _show = new LookShow(new GameLookWorld(_log, _data, _channel), SpellSounds.Timeline, () => Environment.TickCount64,
            ex => { if (Said.Add(ex.Message)) _log?.Warn($"more-spells: a piece of a spell's look: {ex.Message}"); }) { Signalled = spell => SpellSounds.Signals(spell.Name) };
        mod.Context.Tick.Pre -= Tick;
        mod.Context.Tick.Pre += Tick;
        Subscribe(() => Events.On<ServerStoppingEvent>(_ => _show?.Clear()), "a world that stops doesn't empty the spells' shows");
        // SpellEvents takes subscriptions on the tick thread only
        mod.Context.Scheduler.Post(() =>
        {
            Subscribe(() => SpellEvents.OnCast(OnCast, int.MinValue), "spells show nothing as they are cast");
            Subscribe(() => SpellEvents.OnImpact(OnImpact, int.MinValue), "spells show nothing where they strike");
        });
    }

    private static void Subscribe(Func<IDisposable> subscribe, string what)
    {
        try { Subscriptions.Add(subscribe()); }
        catch (Exception ex) when (ex is KilnUnavailableException or InvalidOperationException) { _log?.Warn($"more-spells: {what}: {ex.Message}"); }
    }

    private static void Tick(in TickInfo tick)
    {
        try { _show?.Step(); }
        catch (Exception ex)
        {
            _log?.Warn($"more-spells: a spell's show stopped: {ex.Message}");
            _show?.Clear();
        }
    }

    /// <summary>A zone of <paramref name="caster"/>'s <paramref name="spell"/> appeared (tick thread; the sounds' "SoundZone" native is what
    /// knows).</summary>
    internal static void Zone(string spell, EntityId caster, EntityId zone, WorldPosition at)
    {
        GroundRim.Appeared(spell, at);      // the lights on a ground field's edge, whatever it looks like
        if (Spell(spell) is { } look) _show?.Zone(look, caster, zone, at);
    }

    /// <summary><paramref name="who"/> died or left (tick thread).</summary>
    internal static void Gone(EntityId who) => _show?.Gone(who);

    /// <summary>From the mod's OnUnload: nothing it holds stays up.</summary>
    internal static void Unload()
    {
        foreach (var s in Subscriptions) s.Dispose();
        Subscriptions.Clear();
        _show?.Clear();
        _show = null;
    }

    /// <summary>The "searing-strike-ready" status's effect on each blow (its onHitDealt, "run"). Always true: the blow goes on.</summary>
    [ImpactNative("SearingStrikeLook")]
    public static bool SearingStrikeLook(EntityId caster, EntityId target) => Strike("searing-strike", caster, target);

    /// <summary>The "thunder-strike-ready" statuses' effect on each blow (their onHitDealt, "run"). Always true: the blow goes on.</summary>
    [ImpactNative("ThunderStrikeLook")]
    public static bool ThunderStrikeLook(EntityId caster, EntityId target) => Strike("thunder-strike", caster, target);

    /// <summary>A block's effect struck at <paramref name="at"/> (any thread): the line of the spell's look goes there.</summary>
    internal static void Reached(string name, EntityId caster, Vector3 at)
    {
        if (!caster.IsNone && Spell(name) is { Trace.Count: > 0 } spell)
            _scheduler?.Post(() => _show?.Reached(spell, caster, new WorldPosition(at.X, at.Y, at.Z)));
    }

    /// <summary>A blow of <paramref name="caster"/>'s hurt <paramref name="target"/> (any thread): the "hit" pieces, on them.</summary>
    internal static bool Strike(string name, EntityId caster, EntityId target)
    {
        if (!caster.IsNone && !target.IsNone && Spell(name) is { Hit.Count: > 0 } spell)
            _scheduler?.Post(() => _show?.Struck(spell, caster, target));
        return true;
    }

    // ------------------------------------------------------------------------------------- job threads: read and post -----

    private static void OnCast(ref SpellCastEvent e)
    {
        if (e.IsCanceled || e.Count <= 0 || e.IsNpc || _data.Of(e.Spell) is not { } spell) return;
        var caster = e.Caster;
        var (aim, count) = (e.Direction ?? e.Aim?.Direction, e.Count);
        _scheduler?.Post(() => _show?.Cast(spell, caster, aim, count));
    }

    private static void OnImpact(ref SpellImpactEvent e)
    {
        if (e.IsCanceled || e.IsRepeat || e.IsNpc || _data.Of(e.Spell) is not { } spell) return;
        var (kind, caster, delivery, target, at) = ((LookImpact)(int)e.Kind, e.Caster, e.Delivery, e.Target, e.Position);
        _scheduler?.Post(() => _show?.Impact(spell, kind, caster, delivery, target, at));
    }
}
