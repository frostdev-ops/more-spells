// SPDX-License-Identifier: MIT
// Who pays: what a spell gives back for a hit or a kill (health, mana, a second burst) is for foes, not for furniture. The game's own
// isEnemy, which Kiln's onHit and onKill go through, answers yes for a chair: a thing has no side, and no side is not the player's
// (docs/re/admin-protect.md of Kiln, isEnemyFaction). Since 0.3.5 every spell breaks things, so without this a smashed crate paid like a
// kill. In blocks: "run": "more-spells.AFoe" on the effect; a payout on the caster goes under its "then" (with "on": "caster" the function
// would be asked about the caster).
using System.Runtime.InteropServices;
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
        if (ctx.TryRead<FactionByte>(who, out var own)) return own.Side;
        if (!ctx.TryRead<Tree>(who, out var tree)) return null;
        var root = new EntityId(tree.Root);
        return !root.IsNone && root != who && ctx.TryRead<FactionByte>(root, out var roots) ? roots.Side : null;
    }

    // Written by hand, not Kiln's generated Ecs.Faction: a mod with those carries a stamp of their layout, and Kiln refuses it at load once a game
    // update changes one, a new faction included. These are checked for their size, and a read that no longer fits answers "no".
    [StructLayout(LayoutKind.Sequential, Pack = 1, Size = 1)]
    private struct FactionByte : IGameComponent<FactionByte>
    {
        public static uint Hash => 0xA1F30F21u;
        public static string Name => "Faction";
        public static string QualifiedName => "keen::ecs::Faction";
        public static int Size => 1;
        public static ulong Layout => 0;
        public byte Side;
    }

    /// <summary>ImpactHierarchy: what something belongs to.</summary>
    [StructLayout(LayoutKind.Explicit, Size = 16)]
    private struct Tree : IGameComponent<Tree>
    {
        public static uint Hash => 0xCD3947E0u;
        public static string Name => "ImpactHierarchy";
        public static string QualifiedName => "keen::ecs::ImpactHierarchy";
        public static int Size => 16;
        public static ulong Layout => 0;
        [FieldOffset(4)] public uint Root;
    }
}
