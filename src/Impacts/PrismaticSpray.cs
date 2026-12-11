// Prismatic Spray: every enemy in the cone takes ONE random element, and that element's status.
// Blocks can't pick one at random, so the spell's single hit runs PrismaticRoll first: it moves the hit's damage onto a random
// element and remembers the pick for that target. The five PrismaticIs* checks run on the effect's "then" parts and let
// only the matching status through (a native that returns false skips the rest of its effect).
// All of it runs inside the effect's program on the simulation's thread: no tick-thread API, no blocking.
using System;
using System.Collections.Generic;
using Kiln;

namespace MoreSpells;

public static class PrismaticSpray
{
    private const int Fire = 0, Ice = 1, Lightning = 2, Poison = 3, Shroud = 4, Elements = 5;

    // The pick of the hit that just ran, by target. A target's checks follow its roll at once, so one slot per target is enough;
    // the table is cleared when it grows past what one cast can reach.
    private static readonly Dictionary<uint, int> Picks = new();
    private static readonly object Gate = new();

    /// <summary>The hit's damage, all of it, on one random element out of fire, ice, lightning, poison and shroud.</summary>
    [ImpactNative("PrismaticRoll")]
    public static bool Roll(EntityId target, ref DamageSetup damage)
    {
        var total = damage.Fire + damage.Ice + damage.Lightning + damage.Poison + damage.Fog;
        var pick = Random.Shared.Next(Elements);
        damage = damage with
        {
            Fire = pick == Fire ? total : 0f,
            Ice = pick == Ice ? total : 0f,
            Lightning = pick == Lightning ? total : 0f,
            Poison = pick == Poison ? total : 0f,
            Fog = pick == Shroud ? total : 0f,
        };
        lock (Gate)
        {
            if (Picks.Count > 512) Picks.Clear();
            Picks[target.Value] = pick;
        }
        return true;
    }

    private static bool Is(EntityId target, int element)
    {
        lock (Gate) return Picks.TryGetValue(target.Value, out var pick) && pick == element;
    }

    [ImpactNative("PrismaticIsFire")] public static bool IsFire(EntityId target) => Is(target, Fire);
    [ImpactNative("PrismaticIsIce")] public static bool IsIce(EntityId target) => Is(target, Ice);
    [ImpactNative("PrismaticIsLightning")] public static bool IsLightning(EntityId target) => Is(target, Lightning);
    [ImpactNative("PrismaticIsPoison")] public static bool IsPoison(EntityId target) => Is(target, Poison);
    [ImpactNative("PrismaticIsShroud")] public static bool IsShroud(EntityId target) => Is(target, Shroud);
}
