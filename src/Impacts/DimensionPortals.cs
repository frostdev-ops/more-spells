// SPDX-License-Identifier: MIT
// Dimension Door's doorway: after a jump that moved its caster (CoreSpells.MoveAsync), a portal stands for 20 s at both ends, where they
// left and where they landed. Any player who walks into one (within 1 m of its foot, up to 2.2 m above or 0.5 m below) is moved to the
// other, with the game's teleport (Teleport.To, no ground search: both ends are places a player just stood). A portal moves a player only
// after they have been out of both of its pair: the one who just came through stands in the far door and must step out of it first, so
// nobody is bounced back and forth. A caster has one pair open: a new door closes their last. The look is the "dimension-door-portal"
// VFX (blocks/greater-conjuration.json), played at each end from here for the pair's time. Going through a door looks like the spell's own
// jump (BlinkLooks): the walker's view rushes to the far door for Dimension Door's 0.5 s, and everyone nearby sees the streak.
// The handler is static, so the mod must register this class once:
//     DimensionPortals.Register(this);   // in MoreSpellsMod.OnLoad
// Kiln drops the tick handler with the mod; Register closes every pair and starts again.
using System.Numerics;
using Kiln;

namespace MoreSpells;

/// <summary>Dimension Door's walk-through doorway at both ends of a jump, for <see cref="Seconds"/>.</summary>
public static class DimensionPortals
{
    private const string Mod = "more-spells";

    /// <summary>How long a pair of doors stands.</summary>
    public const double Seconds = 20;
    /// <summary>How near a door's foot a player has to come, across the ground, in metres.</summary>
    internal const double Reach = 1.0;
    /// <summary>How far up from a door's foot a player still counts as in it (a jump through it), and how far down.</summary>
    internal const double Above = 2.2, Below = 0.5;
    /// <summary>How far a player has to be from both doors before a door takes them again.</summary>
    internal const double Clear = 1.6;
    /// <summary>How high the door's middle stands over its foot: the VFX is 2.5 m tall.</summary>
    internal const double MiddleUp = 1.3;
    /// <summary>Pairs open at once, every caster's together; the oldest closes for a new one past this.</summary>
    internal const int MaxPairs = 16;
    /// <summary>How often the doors look for players, in seconds.</summary>
    private static readonly TimeSpan LookEvery = TimeSpan.FromSeconds(0.1);

    /// <summary>The doorway, a Kiln VFX block of this mod.</summary>
    internal static readonly VfxId PortalVfx = VfxId.Named(Mod, "dimension-door-portal");

    /// <summary>One pair of doors. <see cref="Until"/> is an <see cref="Environment.TickCount64"/>.</summary>
    internal sealed class Pair(EntityId caster, WorldPosition a, WorldPosition b, long until)
    {
        public EntityId Caster { get; } = caster;
        public WorldPosition A { get; } = a;
        public WorldPosition B { get; } = b;
        public long Until { get; } = until;
        public VfxHandle? LookA, LookB;
        /// <summary>Players who came through (or stood in a door when it opened) and haven't stepped out of both yet.</summary>
        public readonly HashSet<EntityId> MustLeave = [];
    }

    private static Logger? _log;
    private static Mod? _mod;
    private static readonly object Gate = new();
    private static readonly List<Pair> Pairs = [];
    private static TimeSpan _sinceLook;
    private static bool _lookFailSaid;

    /// <summary>Hooks the doors' look-around to the tick. Call once from the mod's OnLoad (tick thread):
    /// <c>DimensionPortals.Register(this);</c> A second call replaces the first.</summary>
    public static void Register(Mod mod)
    {
        _log = mod.Context.Log;
        if (_mod != null) _mod.Context.Tick.Pre -= Look;
        _mod = mod;
        lock (Gate) Pairs.Clear();
        _sinceLook = TimeSpan.Zero;
        _lookFailSaid = false;
        mod.Context.Tick.Pre -= Look;
        mod.Context.Tick.Pre += Look;
    }

    /// <summary>Tick thread. Opens a pair of doors for <paramref name="caster"/>, who just went from <paramref name="from"/> to
    /// <paramref name="to"/> (their feet), and closes the last pair they opened.</summary>
    public static void Open(EntityId caster, WorldPosition from, WorldPosition to)
    {
        var pair = new Pair(caster, from, to, Environment.TickCount64 + (long)(Seconds * 1000));
        pair.MustLeave.Add(caster);   // they stand in the far door now
        try
        {
            // whoever stands in a door as it opens has to step out and back in: nobody is taken by a door that appeared on them
            foreach (var player in Players.All)
                if (player.Entity != caster && Players.PositionOf(player.Entity) is { } feet && (InDoor(from, feet) || InDoor(to, feet)))
                    pair.MustLeave.Add(player.Entity);
        }
        catch (Exception ex)
        {
            _log?.Info($"more-spells: Dimension Door's doors opened without a look at who stands in them: {ex.Message}");
        }
        List<Pair> closed;
        lock (Gate)
        {
            closed = Pairs.Where(p => p.Caster == caster).ToList();
            foreach (var p in closed) Pairs.Remove(p);
            while (Pairs.Count >= MaxPairs) { closed.Add(Pairs[0]); Pairs.RemoveAt(0); }
            Pairs.Add(pair);
        }
        foreach (var p in closed) Hide(p);
        Show(pair);
    }

    /// <summary>Whether a player whose feet are at <paramref name="feet"/> stands in the door whose foot is <paramref name="door"/>. Pure.</summary>
    internal static bool InDoor(WorldPosition door, WorldPosition feet)
    {
        var dx = feet.X - door.X; var dz = feet.Z - door.Z; var dy = feet.Y - door.Y;
        return dx * dx + dz * dz <= Reach * Reach && dy <= Above && dy >= -Below;
    }

    /// <summary>Whether a player at <paramref name="feet"/> is clear of a door at <paramref name="door"/>: far enough that it may take them
    /// again once they come back. Pure.</summary>
    internal static bool ClearOf(WorldPosition door, WorldPosition feet) =>
        !InDoor(door, feet) && door.DistanceTo(feet) > Clear;

    /// <summary>Where a door in <paramref name="pair"/> sends a player at <paramref name="feet"/>, if one does, and notes them as having to
    /// step out first next time. Null: no door takes them now. Updates who has stepped out. Pure but for the pair's set.</summary>
    internal static WorldPosition? Through(Pair pair, EntityId player, WorldPosition feet)
    {
        if (pair.MustLeave.Contains(player))
        {
            if (ClearOf(pair.A, feet) && ClearOf(pair.B, feet)) pair.MustLeave.Remove(player);
            return null;
        }
        WorldPosition? to = InDoor(pair.A, feet) ? pair.B : InDoor(pair.B, feet) ? pair.A : null;
        if (to != null) pair.MustLeave.Add(player);
        return to;
    }

    // Tick thread: ten times a second, every player in game against every open door.
    private static void Look(in TickInfo tick)
    {
        _sinceLook += tick.ClockDeltaTime;
        if (_sinceLook < LookEvery) return;
        _sinceLook = TimeSpan.Zero;
        List<Pair> open, ended = [];
        var now = Environment.TickCount64;
        lock (Gate)
        {
            if (Pairs.Count == 0) return;
            foreach (var p in Pairs) if (now >= p.Until) ended.Add(p);
            foreach (var p in ended) Pairs.Remove(p);
            open = [.. Pairs];
        }
        foreach (var p in ended) Hide(p);
        if (open.Count == 0) return;
        try
        {
            foreach (var player in Players.All)
            {
                if (!player.InGame || player.IsDead) continue;
                if (Players.PositionOf(player.Entity) is not { } feet) continue;
                foreach (var pair in open)
                {
                    WorldPosition? to;
                    lock (Gate) to = Through(pair, player.Entity, feet);
                    if (to is not { } dest) continue;
                    _ = MoveAsync(player.Entity, feet, dest);
                    break;   // one door a look
                }
            }
        }
        catch (Exception ex)
        {
            if (_lookFailSaid) return;
            _lookFailSaid = true;
            _log?.Warn($"more-spells: Dimension Door's doors can't see the players (they stand, but take nobody): {ex.Message}");
        }
    }

    // Tick thread up to the await (Look), and back on it after (Look runs under the mod's scheduler, which the await returns to): moves
    // a player who walked into a door at from to the other door at to, with the spell's own look (BlinkLooks: the rush is told before
    // the move, ended if the game refuses it; the streak once they moved).
    private static async Task MoveAsync(EntityId player, WorldPosition from, WorldPosition to)
    {
        var rush = BlinkLooks.Rush(player, CoreSpells.DoorJump, from, to);   // never throws
        TeleportResult result;
        try
        {
            result = await Teleport.To(player, to, new TeleportOptions { FindGround = false });
        }
        catch (OperationCanceledException)
        {
            return;   // the mod unloads
        }
        catch (Exception ex)
        {
            _log?.Warn($"more-spells: Dimension Door's door for {player}: {ex.Message}");
            BlinkLooks.CancelRush(player, rush);
            return;
        }
        if (!result.Moved)
        {
            _log?.Info($"more-spells: Dimension Door's door did not move {player} ({result.Reason})");
            BlinkLooks.CancelRush(player, rush);
            return;
        }
        try
        {
            if (Vfx.Available) Vfx.PlayAt(VfxId.Game(CoreSpells.BlinkFlash), result.Position);
        }
        catch (Exception ex)
        {
            _log?.Warn($"more-spells: Dimension Door's door flash for {player}: {ex.Message}");
        }
        BlinkLooks.Streak(from, result.Position);   // never throws
    }

    // The doorways stand upright over each foot; Kiln clients as far off as the door's reach see them (the caster arrives 120 m away).
    internal static Quaternion Facing(WorldPosition from, WorldPosition to) =>
        Quaternion.CreateFromAxisAngle(Vector3.UnitY, (float)Math.Atan2(to.X - from.X, to.Z - from.Z));

    private static void Show(Pair p)
    {
        try
        {
            if (!Vfx.Available) return;
            var life = TimeSpan.FromSeconds(Seconds);
            var relay = (float)(CoreSpells.DoorRange + 80);
            p.LookA = Vfx.PlayAt(PortalVfx, Middle(p.A), Facing(p.A, p.B), lifetime: life, radius: relay);
            p.LookB = Vfx.PlayAt(PortalVfx, Middle(p.B), Facing(p.B, p.A), lifetime: life, radius: relay);
        }
        catch (Exception ex)
        {
            _log?.Warn($"more-spells: Dimension Door's doorway can't be shown (the doors still work): {ex.Message}");
        }
    }

    private static void Hide(Pair p)
    {
        try
        {
            if (p.LookA is { } a) Vfx.Stop(a, immediate: true);
            if (p.LookB is { } b) Vfx.Stop(b, immediate: true);
        }
        catch (Exception ex)
        {
            _log?.Info($"more-spells: Dimension Door's doorway didn't stop: {ex.Message}");
        }
    }

    private static WorldPosition Middle(WorldPosition foot) => foot with { Y = foot.Y + MiddleUp };
}
