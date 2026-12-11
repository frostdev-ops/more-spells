// SPDX-License-Identifier: MIT
// What the core spells do that their data can't say yet.
//
// Blink: its block's effect names the native Blink (Eternal Blink: BlinkEternal). A native runs inside the effect's program, where no
// tick-thread API works, so it only posts the jump to the tick thread. There the jump reads the camera's aim (PlayerStates.AimOf), finds the
// spot with a voxel ray along it, checks there is ground under that spot and nothing between the caster and it, and moves the caster with
// the game's teleport. The flash plays where they land (the block plays the one where they left). A spot it can't use gives the charge
// back (Eternal Blink has no charge to give).
// TODO(32.37 A): Kiln's own teleport effect at "aim" (kiln.AimPoint), in place of all of this, and a marker at the aim point while casting.
//
// Drain Life: the beam is the game's Shroud Beam with its own numbers (content/core.json). A hit it lands heals its caster a quarter of the
// health the target really lost (EntityDamagedEvent's Amount: after armour, never more than the target had). The hit is Drain Life's when
// Kiln's hit cause names its item. The handler is static, so the mod must register this class once:
//     CoreSpells.Register(this);   // in MoreSpellsMod.OnLoad
// Kiln drops the subscription when the mod unloads, and a reload starts these statics afresh; Register clears them all the same.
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
    private const double Slack = 3;

    private static Logger? _log;
    private static Scheduler? _scheduler;
    private static readonly List<IDisposable> Subscriptions = [];
    private static readonly object Gate = new();
    // What is left of each caster's heal below one whole point, so a beam's small hits add up instead of rounding to nothing.
    private static readonly Dictionary<EntityId, double> HealLeft = new();
    private static ItemId _drainLife, _drainLifeEternal;

    /// <summary>Subscribes Drain Life's heal and keeps the tick thread's scheduler for Blink. Call once from the mod's OnLoad:
    /// <c>CoreSpells.Register(this);</c> A second call replaces the first, so nothing runs twice.</summary>
    public static void Register(Mod mod)
    {
        _log = mod.Context.Log;
        _scheduler = mod.Context.Scheduler;
        foreach (var s in Subscriptions) s.Dispose();
        Subscriptions.Clear();
        lock (Gate) HealLeft.Clear();
        _drainLife = new ItemId(NewContent.IdOf(DrainLifeGuid));
        _drainLifeEternal = new ItemId(NewContent.IdOf(DrainLifeEternalGuid));
        try { Subscriptions.Add(Events.On<EntityDamagedEvent>(OnDamaged)); }
        catch (KilnUnavailableException ex) { _log?.Warn($"more-spells: Drain Life will not heal here, hits are not reported: {ex.Message}"); }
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

    private static void BlinkNow(EntityId caster, double range, string? refund)
    {
        try
        {
            if (FindSpot(caster, range, out var landing) is { } why)
            {
                _log?.Info($"more-spells: Blink for {caster} stays put: {why}");
                if (refund != null) _ = GiveAsync(caster, refund, 1);
                return;
            }
            _ = MoveAsync(caster, landing, refund);
        }
        catch (Exception ex)
        {
            _log?.Warn($"more-spells: Blink for {caster}: {ex.Message}");
        }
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
        if (!float.IsFinite(dir.X)) return "no aim direction";

        // The camera is behind the character: the ray starts where the view line passes the character, so a wall behind them is no target.
        var start = Along(aim.Origin, dir, Math.Max(0, Dot(dir, chest, aim.Origin)));
        var end = Along(start, dir, range + Chest);
        var ray = Queries.RaycastVoxels(start, end);
        if (!ray.Ok) return $"the aim ray was not read ({ray.Reason})";
        var spot = ClampToReach(feet, ray.Hit is { } wall ? Along(wall.Position, dir, -WallGap) : end, range);

        var ground = Queries.GroundBelow(Up(spot, 1), GroundReach);
        if (!ground.Ok) return $"the ground was not read ({ground.Reason})";
        if (ground.Hit is not { } floor) return "no ground there";
        if (floor.Position.DistanceTo(feet) > range + Slack) return "too far";

        var sight = Queries.RaycastVoxels(chest, Up(floor.Position, Chest));
        if (!sight.Ok) return $"the sight line was not read ({sight.Reason})";
        if (sight.Hit != null) return "something is in the way";
        landing = floor.Position;
        return null;
    }

    private static async Task MoveAsync(EntityId caster, WorldPosition landing, string? refund)
    {
        try
        {
            var result = await Teleport.To(caster, landing, new TeleportOptions { FindGround = true });
            if (!result.Moved)
            {
                _log?.Info($"more-spells: Blink for {caster} did not move them ({result.Reason})");
                if (refund != null) await GiveAsync(caster, refund, 1);
                return;
            }
            if (Vfx.Available) Vfx.PlayAt(VfxId.Game(BlinkFlash), result.Position);
        }
        catch (Exception ex)
        {
            _log?.Warn($"more-spells: Blink for {caster}: {ex.Message}");
        }
    }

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

    /// <summary>The whole points of heal <paramref name="caster"/> gets for <paramref name="healthTaken"/> more health taken by Drain Life;
    /// the fraction left over waits for the next hit.</summary>
    internal static int TakeHeal(EntityId caster, double healthTaken)
    {
        if (!(healthTaken > 0)) return 0;
        lock (Gate)
        {
            var total = HealLeft.GetValueOrDefault(caster) + healthTaken * DrainShare;
            var whole = (int)Math.Floor(total);
            HealLeft[caster] = total - whole;
            if (HealLeft.Count > 256) HealLeft.Clear();   // casters come and go: never let the leftovers grow
            return whole;
        }
    }

    private static void OnDamaged(EntityDamagedEvent e)
    {
        if (e.Amount <= 0 || e.OwnerPlayer.IsNone) return;   // the cheap checks first: only a player's hit can be a Drain Life hit
        try
        {
            var cause = Abilities.CauseOf(e);
            if (!IsDrainLife(cause.Item)) return;
            var caster = cause.OwnerPlayer.IsNone ? e.OwnerPlayer : cause.OwnerPlayer;
            if (caster == e.Target) return;
            var heal = TakeHeal(caster, e.Amount);
            if (heal > 0) Combat.Heal(caster, heal);
        }
        catch (Exception ex)
        {
            _log?.Warn($"more-spells: Drain Life's heal for a hit on {e.Target}: {ex.Message}");
        }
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
