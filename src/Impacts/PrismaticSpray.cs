// SPDX-License-Identifier: MIT
// Prismatic Spray: every enemy in the cone takes ONE random element, and that element's status.
// Blocks can't pick one at random, so the spell's single hit runs PrismaticRoll first: it moves the hit's damage onto a random element
// and remembers the pick for that cast and target. The five PrismaticIs* checks run on the effect's "then" parts and let only the
// matching status through (a native that returns false skips the rest of its effect).
//
// Why the damage is there to move: at the start of the cone's program the game writes the used items' damage (the spell's power plus the
// staff's) into the program's first DamageSetup variable, and Kiln.Blocks makes that variable the main hit's, which is the one a Run
// native's "damage" binds (Kiln docs/re/abilities.md, "A used item's damage"; Kiln.Blocks EffectEmitter.DamagePart). Run fires after that,
// right before the hit is dealt. The cone hits every target from that one variable, so the roll keeps the total and only moves it.
//
// All of it runs inside the effect's program, on the thread that runs it: no tick-thread API, no blocking. The roll and the checks of one
// target follow each other in one call of the program, so a pick is keyed by the program instance and the target.
using Kiln;

namespace MoreSpells;

/// <summary>The natives of Prismatic Spray.</summary>
public static class PrismaticSpray
{
    internal const int Fire = 0, Ice = 1, Lightning = 2, Poison = 3, Shroud = 4, Elements = 5;
    private const int MaxPicks = 512;

    private static readonly Dictionary<(uint Instance, EntityId Target), int> Picks = new();
    private static readonly object Gate = new();

    /// <summary>The hit's magical damage, all of it, on one random element out of fire, ice, lightning, poison and shroud.</summary>
    [ImpactNative("PrismaticRoll")]
    public static bool Roll(in NativeContext ctx, EntityId target, ref DamageSetup damage) => RollFor(ctx.ImpactId, target, ref damage);

    /// <summary><see cref="Roll"/> for one program instance: the lab tests call it with an instance of their own.</summary>
    internal static bool RollFor(uint instance, EntityId target, ref DamageSetup damage)
    {
        var total = damage.Fire + damage.Ice + damage.Lightning + damage.Poison + damage.Fog;
        var pick = Random.Shared.Next(Elements);
        damage.Fire = pick == Fire ? total : 0f;
        damage.Ice = pick == Ice ? total : 0f;
        damage.Lightning = pick == Lightning ? total : 0f;
        damage.Poison = pick == Poison ? total : 0f;
        damage.Fog = pick == Shroud ? total : 0f;
        lock (Gate)
        {
            if (Picks.Count >= MaxPicks) Picks.Clear();   // what one cast reaches is far fewer; an older cast's picks are long used
            Picks[(instance, target)] = pick;
        }
        return true;
    }

    /// <summary>The element <see cref="Roll"/> picked for this cast and target, or -1.</summary>
    internal static int PickOf(uint instance, EntityId target)
    {
        lock (Gate) return Picks.TryGetValue((instance, target), out var pick) ? pick : -1;
    }

    [ImpactNative("PrismaticIsFire")] public static bool IsFire(in NativeContext ctx, EntityId target) => PickOf(ctx.ImpactId, target) == Fire;
    [ImpactNative("PrismaticIsIce")] public static bool IsIce(in NativeContext ctx, EntityId target) => PickOf(ctx.ImpactId, target) == Ice;
    [ImpactNative("PrismaticIsLightning")] public static bool IsLightning(in NativeContext ctx, EntityId target) => PickOf(ctx.ImpactId, target) == Lightning;
    [ImpactNative("PrismaticIsPoison")] public static bool IsPoison(in NativeContext ctx, EntityId target) => PickOf(ctx.ImpactId, target) == Poison;
    [ImpactNative("PrismaticIsShroud")] public static bool IsShroud(in NativeContext ctx, EntityId target) => PickOf(ctx.ImpactId, target) == Shroud;
}
