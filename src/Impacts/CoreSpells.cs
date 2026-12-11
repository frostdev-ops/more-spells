// SPDX-License-Identifier: MIT
// What the core spells do that their data can't say yet.
//
// Blink: its block's effect names the native Blink (Eternal Blink: BlinkEternal). The effect runs when the cast ends. A native runs inside
// the effect's program, where no tick-thread API works, so it only posts the jump to the tick thread, a step later. There the jump checks
// that the caster is still in the game and alive, reads the camera's aim (PlayerStates.AimOf), and finds the spot: a voxel ray along the
// aim, the ground below the spot (not from inside terrain), room to stand there, and a clear way from the caster's chest to it with the
// game's closed doors counted (VoxelLineOfSight with SeeDoors). The reach is measured on the server from the caster's own position; the
// client's camera only picks the direction. The caster then moves with the game's teleport onto that exact spot (no ground search: it
// could move them up to 10 m, past these checks). The flash plays where they land (the block plays the one where they left). A spot it
// can't use gives the charge back once (Eternal Blink has no charge to give).
// TODO(32.37 A): Kiln's own teleport effect at "aim" (kiln.AimPoint), in place of all of this, and a marker at the aim point while casting.
//
// Drain Life: the beam is the game's Shroud Beam with its own numbers (content/core.json). A hit of the beam itself heals its caster a
// quarter of the health the target really lost (EntityDamagedEvent's Amount: after armour, never more than the target had). The hit is
// Drain Life's when Kiln's hit cause names one of its items and is a direct hit: a perk's proc, a damage-over-time tick (the Shroud debuff
// the copy still carries) or any other spell heals nothing. A dead caster is not healed (a heal would raise them). The fraction below a
// whole point is kept per caster and dropped when they leave. The handlers are static, so the mod must register this class once:
//     CoreSpells.Register(this);   // in MoreSpellsMod.OnLoad
// Kiln drops the subscriptions when the mod unloads, and a reload starts these statics afresh; Register clears them all the same.
using System.Numerics;
using Kiln;

namespace MoreSpells;

/// <summary>Blink's jump and Drain Life's heal.</summary>
public static class CoreSpells
{
    private const string ModId = "more-spells";

    /// <summary>How far Blink reaches from the caster's feet, in metres.</summary>
    internal const double BlinkRange = 25;
    /// <summary>How far Eternal Blink reaches.</summary>
    internal const double BlinkEternalRange = 35;
    /// <summary>The flash at both ends of a blink.</summary>
    internal const string BlinkFlash = "VFX_Skill_Blink_Attack_Explosion";
    /// <summary>The share of the health Drain Life takes that heals its caster.</summary>
    internal const double DrainShare = 0.25;

    /// <summary>The GUIDs of Drain Life's two items (content/core.json): their item ids are what a hit's cause names.</summary>
    internal static readonly Guid DrainLifeGuid = Guid.Parse("e88cbc8c-edc4-55b7-9885-ab2b32f7b50b");
    internal static readonly Guid DrainLifeEternalGuid = Guid.Parse("5e4d7518-c7bf-5952-b048-91392b7eb9d1");

    // Where on the body a sight line starts and ends: about the chest.
    private const double Chest = 1.5;
    // How far below the aimed spot ground may be.
    private const double GroundReach = 20;
    // How far short of a wall the spot is taken, so the caster lands in front of it and not in it.
    private const double WallGap = 0.6;
    // How much farther than the reach the landing may be (the ground below the spot on a slope).
    internal const double Slack = 3;
    // The room a character needs above the ground: from just over the floor to above the head.
    private const double Feet = 0.25, Head = 1.9;
    // How far the landing is set above the ground's surface, so the caster lands on it and not in it.
    private const double Lift = 0.1;
    // How far from the caster's chest the camera's view line may pass: the third-person camera looks past the character, never from afar.
    private const double AimSlack = 5;
    // A landing nearer than this is no blink.
    private const double MinBlink = 1;

    private static Logger? _log;
    private static Scheduler? _scheduler;
    private static readonly List<IDisposable> Subscriptions = [];
    private static readonly object Gate = new();
    // What is left of each caster's heal below one whole point, so a beam's small hits add up instead of rounding to nothing.
    private static readonly Dictionary<EntityId, double> HealLeft = new();
    private static ItemId _drainLife, _drainLifeEternal;
    private static bool _doorsOffSaid;

    /// <summary>Subscribes Drain Life's heal and the leave that clears it, and keeps the tick thread's scheduler for Blink. Call once from
    /// the mod's OnLoad: <c>CoreSpells.Register(this);</c> A second call replaces the first, so nothing runs twice.</summary>
    public static void Register(Mod mod)
    {
        _log = mod.Context.Log;
        _scheduler = mod.Context.Scheduler;
        foreach (var s in Subscriptions) s.Dispose();
        Subscriptions.Clear();
        lock (Gate) HealLeft.Clear();
        _doorsOffSaid = false;
        _drainLife = new ItemId(NewContent.IdOf(DrainLifeGuid));
        _drainLifeEternal = new ItemId(NewContent.IdOf(DrainLifeEternalGuid));
        Subscribe<EntityDamagedEvent>(OnDamaged, "Drain Life will not heal here, hits are not reported");
        Subscribe<PlayerLeftEvent>(OnLeft, "players leaving are not reported");
    }

    private static void Subscribe<T>(Action<T> handler, string what) where T : KilnEvent
    {
        try { Subscriptions.Add(Events.On(handler)); }
        catch (KilnUnavailableException ex) { _log?.Warn($"more-spells: {what}: {ex.Message}"); }
    }

    // ------------------------------------------------------------------------------------------------------- Blink -----

    /// <summary>Blink's effect on the caster: the jump, a step later on the tick thread.</summary>
    [ImpactNative("Blink")]
    public static bool Blink(EntityId caster) => PostBlink(caster, BlinkRange, "blink");

    /// <summary>Eternal Blink's effect on the caster: the jump, farther, and no charge to give back.</summary>
    [ImpactNative("BlinkEternal")]
    public static bool BlinkEternal(EntityId caster) => PostBlink(caster, BlinkEternalRange, null);

    private static bool PostBlink(EntityId caster, double range, string? refund)
    {
        if (caster.IsNone || _scheduler is not { } scheduler) return false;
        scheduler.Post(() => BlinkNow(caster, range, refund));
        return true;
    }

    /// <summary>Tick thread. Either moves the caster (MoveAsync gives the charge back if the move fails) or gives the charge back here:
    /// never both, and at most once.</summary>
    private static void BlinkNow(EntityId caster, double range, string? refund)
    {
        string why;
        try
        {
            if (Players.Find(caster) is not { } player || !Players.IsPlayer(caster))
            {
                _log?.Info($"more-spells: Blink for {caster}: they left before the jump");
                return;   // nobody to move, and nobody to give a charge to
            }
            if (player.IsDead) why = "they are dead";
            else if (FindSpot(caster, range, out var landing) is { } no) why = no;
            else
            {
                _ = MoveAsync(caster, landing, refund);
                return;
            }
        }
        catch (Exception ex)
        {
            why = ex.Message;   // nothing moved: the move starts only above
        }
        _log?.Info($"more-spells: Blink for {caster} stays put: {why}");
        if (refund != null) _ = GiveAsync(caster, refund, 1);
    }

    /// <summary>Where a blink of <paramref name="caster"/> lands: null and <paramref name="landing"/> when it can go, else why not.
    /// Tick thread.</summary>
    private static string? FindSpot(EntityId caster, double range, out WorldPosition landing)
    {
        landing = default;
        if (PlayerStates.AimOf(caster) is not { } aim) return "no aim from the player's game yet";
        if (World.Position(caster) is not { } feet) return "no position";
        var chest = Up(feet, Chest);
        var dir = Vector3.Normalize(aim.Direction);
        if (!float.IsFinite(dir.X) || !float.IsFinite(dir.Y) || !float.IsFinite(dir.Z)) return "no aim direction";

        // The camera is behind the character: the ray starts where the view line passes the character, so a wall behind them is no target.
        // The camera comes from the player's game: a view line that passes far from the character is no aim of theirs.
        var start = Along(aim.Origin, dir, Math.Max(0, Dot(dir, chest, aim.Origin)));
        if (start.DistanceTo(chest) > AimSlack) return "the aim does not pass the caster";
        var end = Along(start, dir, range + Chest);
        var ray = Queries.RaycastVoxels(start, end);
        if (!ray.Ok) return $"the aim ray was not read ({ray.Reason})";
        var spot = ClampToReach(feet, ray.Hit is { } wall ? Along(wall.Position, dir, -WallGap) : end, range);

        var ground = Queries.GroundBelow(Up(spot, 1), GroundReach);
        if (!ground.Ok) return $"the ground was not read ({ground.Reason})";
        if (ground.Hit is not { } floor) return "no ground there";
        if (floor.Distance <= 0.01) return "the spot is inside terrain";   // a ray that starts inside a voxel hits at once
        if (!InReach(feet, floor.Position, range)) return "too far";
        if (floor.Position.DistanceTo(feet) < MinBlink) return "too close";

        var room = Queries.RaycastVoxels(Up(floor.Position, Feet), Up(floor.Position, Head));
        if (!room.Ok) return $"the room there was not read ({room.Reason})";
        if (room.Hit != null) return "no room to stand there";

        var sight = Sight(caster, feet, floor.Position);
        if (!sight.Ok) return $"the way there was not read ({sight.Reason})";
        if (!sight.Visible) return sight.Door is { } door ? $"{door.DisplayName} is closed" : "something is in the way";
        landing = Up(floor.Position, Lift);
        return null;
    }

    /// <summary>The way from the caster's chest to the chest of someone standing on <paramref name="floor"/>: voxels and the game's closed
    /// doors. Both ends are offsets from the caster, so the server's own position of the caster is where it starts.</summary>
    private static VoxelSightResult Sight(EntityId caster, WorldPosition feet, WorldPosition floor)
    {
        var from = new WorldPosition(0, Chest, 0);
        var to = new WorldPosition(floor.X - feet.X, floor.Y - feet.Y + Chest, floor.Z - feet.Z);
        try
        {
            return Queries.VoxelLineOfSight(caster, caster, new VoxelSightOptions { FromOffset = from, ToOffset = to, SeeDoors = true });
        }
        catch (KilnUnavailableException ex)
        {
            if (!_doorsOffSaid) _log?.Warn($"more-spells: Blink cannot see doors here, only voxels: {ex.Message}");
            _doorsOffSaid = true;
            return Queries.VoxelLineOfSight(caster, caster, new VoxelSightOptions { FromOffset = from, ToOffset = to });
        }
    }

    private static async Task MoveAsync(EntityId caster, WorldPosition landing, string? refund)
    {
        TeleportResult result;
        try
        {
            result = await Teleport.To(caster, landing, new TeleportOptions { FindGround = false });
        }
        catch (OperationCanceledException)
        {
            return;   // the mod unloads: the move may still happen, so no charge back
        }
        catch (Exception ex)
        {
            _log?.Warn($"more-spells: Blink for {caster}: {ex.Message}");
            if (refund != null) await GiveAsync(caster, refund, 1);
            return;
        }
        if (!result.Moved)
        {
            _log?.Info($"more-spells: Blink for {caster} did not move them ({result.Reason})");
            if (refund != null) await GiveAsync(caster, refund, 1);
            return;
        }
        try
        {
            if (Vfx.Available) Vfx.PlayAt(VfxId.Game(BlinkFlash), result.Position);
        }
        catch (Exception ex)
        {
            _log?.Warn($"more-spells: Blink's flash for {caster}: {ex.Message}");
        }
    }

    /// <summary>Whether a landing at <paramref name="to"/> is within <paramref name="range"/> (and the slope's slack) of
    /// <paramref name="from"/>.</summary>
    internal static bool InReach(WorldPosition from, WorldPosition to, double range) => from.DistanceTo(to) <= range + Slack;

    /// <summary><paramref name="spot"/>, or the point on the way to it that is <paramref name="range"/> from <paramref name="from"/>
    /// when it is farther.</summary>
    internal static WorldPosition ClampToReach(WorldPosition from, WorldPosition spot, double range)
    {
        var d = from.DistanceTo(spot);
        if (d <= range || d <= 0) return spot;
        var k = range / d;
        return new WorldPosition(from.X + (spot.X - from.X) * k, from.Y + (spot.Y - from.Y) * k, from.Z + (spot.Z - from.Z) * k);
    }

    private static WorldPosition Up(WorldPosition p, double metres) => p with { Y = p.Y + metres };

    private static WorldPosition Along(WorldPosition p, Vector3 dir, double metres) =>
        new(p.X + dir.X * metres, p.Y + dir.Y * metres, p.Z + dir.Z * metres);

    /// <summary>How far along <paramref name="dir"/> from <paramref name="origin"/> the point nearest <paramref name="p"/> is.</summary>
    private static double Dot(Vector3 dir, WorldPosition p, WorldPosition origin) =>
        (p.X - origin.X) * dir.X + (p.Y - origin.Y) * dir.Y + (p.Z - origin.Z) * dir.Z;

    // -------------------------------------------------------------------------------------------------- Drain Life -----

    /// <summary>Whether a hit's item is one of Drain Life's.</summary>
    internal static bool IsDrainLife(ItemId item) => !item.IsNone && (item == _drainLife || item == _drainLifeEternal);

    /// <summary>Who a hit heals: the caster when it is Drain Life's beam itself (a direct hit of one of its items) on someone else; else
    /// nobody. <paramref name="owner"/> is the hit's own player, for a cause that names none.</summary>
    internal static EntityId? DrainCaster(HitCause cause, EntityId owner, EntityId target)
    {
        if (cause.Kind != HitCauseKind.Direct || !IsDrainLife(cause.Item)) return null;
        var caster = cause.OwnerPlayer.IsNone ? owner : cause.OwnerPlayer;
        return caster.IsNone || caster == target ? null : caster;
    }

    /// <summary>The whole points of heal <paramref name="caster"/> gets for <paramref name="healthTaken"/> more health taken by Drain Life;
    /// the fraction left over waits for the next hit.</summary>
    internal static int TakeHeal(EntityId caster, double healthTaken)
    {
        if (!(healthTaken > 0) || !double.IsFinite(healthTaken)) return 0;
        lock (Gate)
        {
            var total = HealLeft.GetValueOrDefault(caster) + healthTaken * DrainShare;
            var whole = (int)Math.Floor(total);
            HealLeft[caster] = total - whole;
            return whole;
        }
    }

    /// <summary>Drops what is kept for <paramref name="caster"/>, so whoever gets the entity id next starts clean.</summary>
    internal static void Forget(EntityId caster)
    {
        lock (Gate) HealLeft.Remove(caster);
    }

    /// <summary>Whether a fraction is kept for <paramref name="caster"/> (tests).</summary>
    internal static bool Keeps(EntityId caster)
    {
        lock (Gate) return HealLeft.ContainsKey(caster);
    }

    private static void OnDamaged(EntityDamagedEvent e)
    {
        if (e.Amount <= 0 || e.OwnerPlayer.IsNone) return;   // the cheap checks first: only a player's hit can be a Drain Life hit
        try
        {
            if (DrainCaster(Abilities.CauseOf(e), e.OwnerPlayer, e.Target) is not { } caster) return;
            if (!Players.IsPlayer(caster) || Combat.GetHealth(caster) is not { Dead: false }) return;   // a heal would raise the dead
            var heal = TakeHeal(caster, e.Amount);
            if (heal > 0) Combat.Heal(caster, heal);
        }
        catch (Exception ex)
        {
            _log?.Warn($"more-spells: Drain Life's heal for a hit on {e.Target}: {ex.Message}");
        }
    }

    private static void OnLeft(PlayerLeftEvent e)
    {
        try { Forget(e.Player.Entity); }
        catch (Exception ex) { _log?.Warn($"more-spells: a player left: {ex.Message}"); }
    }

    // ------------------------------------------------------------------------------------------------------ shared -----

    /// <summary>Gives a block's item (a charge back) with the game's "+N" popup.</summary>
    private static async Task GiveAsync(EntityId who, string block, int count)
    {
        try
        {
            if (Blocks.Find(block, ModId) is not { } item) return;
            var result = await Items.Give(who, item.GameName, count, null, GiveOptions.Notify);
            if (!result.Ok) _log?.Warn($"more-spells: giving {count} {block} to {who}: {result.Reason}");
        }
        catch (Exception ex)
        {
            _log?.Warn($"more-spells: giving {count} {block} to {who}: {ex.Message}");
        }
    }
}
