// SPDX-License-Identifier: MIT
// Who pays: what a spell gives back for a hit or a kill (health, mana, a second burst) is for foes, not for furniture. The game's own
// isEnemy, which Kiln's onHit and onKill go through, answers yes for a chair: a thing has no side, and no side is not the player's
// (docs/re/admin-protect.md of Kiln, isEnemyFaction). Since 0.3.5 every spell breaks things, so without this a smashed crate paid like a
// kill. In blocks: "run": "more-spells.AFoe" on the effect; a payout on the caster goes under its "then" (with "on": "caster" the function
// would be asked about the caster).
using Kiln;

namespace MoreSpells;

internal static class Foes
{
    /// <summary>Tick thread. Whether something has a side: every creature and player has one, a thing of the world has none, or the
    /// Environment's (0). Something already gone has none either.</summary>
    internal static bool IsFoe(EntityId target) => World.TryRead<byte>(target, "Faction", out var side) && side != 0;

    /// <summary>The same inside a program: the target's side, or that of what it belongs to (a weak spot has its creature's), as the game's
    /// own reads go. Where sides cannot be read at all, not even the caster's, it says yes, so no reward is lost to that.</summary>
    [ImpactNative("AFoe")]
    public static bool AFoe(in NativeContext ctx, EntityId caster, EntityId target) =>
        Side(ctx, target) is > 0 || Side(ctx, caster) is null;

    private static byte? Side(in NativeContext ctx, EntityId who)
    {
        if (who.IsNone) return null;
        if (ctx.TryRead<Ecs.Faction>(who, out var own)) return (byte)own.faction;
        if (!ctx.TryRead<Ecs.ImpactHierarchy>(who, out var tree)) return null;
        var root = new EntityId((uint)tree.rootImpactId);
        return !root.IsNone && root != who && ctx.TryRead<Ecs.Faction>(root, out var roots) ? (byte)roots.faction : null;
    }
}
