// SPDX-License-Identifier: MIT
// Who pays: what a spell gives back for a hit or a kill (health, mana, a second burst) is for foes, not for furniture. The game's own
// isEnemy, which Kiln's onHit and onKill go through, answers yes for a chair: a thing has no side, and no side is not the player's
// (docs/re/admin-protect.md of Kiln, isEnemyFaction). Since 0.3.5 every spell breaks things, so without this a smashed crate paid like a
// kill. In blocks: "run": "more-spells.AFoe" on the effect; a payout on the caster goes under its "then" (with "on": "caster" the function
// would be asked about the caster).
//
// What tells a creature from a thing is Movement, the component with its walking speeds: all 708 templates of creatures and players have it
// (server exe 8fbc801b), and of the 11,746 others only an ally's ice totem and the building spark. The side (Faction) does not tell them
// apart: traps, mines, fog barrels, nests, bone piles and training dummies have that component too.
using System.Runtime.InteropServices;
using Kiln;

namespace MoreSpells;

internal static class Foes
{
    /// <summary>Tick thread. Whether something is a creature or a player. A thing is not, and neither is what is already gone.</summary>
    internal static bool IsFoe(EntityId target) => World.TryRead<byte>(target, "Movement", out _);

    /// <summary>Tick thread. Whether what <paramref name="caster"/>'s spell struck has life to give: a creature, its weak spot or a player. Where
    /// not even the caster reads as one it says yes, as <see cref="AFoe"/> does: a heal that comes is also seen and heard.</summary>
    internal static bool HasLife(EntityId caster, EntityId struck) => !struck.IsNone && (OfFoe(struck) || !IsFoe(caster));

    private static bool OfFoe(EntityId struck) =>
        IsFoe(struck) || World.TryRead<Tree>(struck, "ImpactHierarchy", out var tree) && tree.Root != 0 && IsFoe(new EntityId(tree.Root));

    /// <summary>The same inside a program, where a weak spot counts as the creature it belongs to. Where not even the caster reads as one
    /// (the reads are off, or a game update renamed the component) it says yes, so no reward is lost to that.</summary>
    [ImpactNative("AFoe")]
    public static bool AFoe(in NativeContext ctx, EntityId caster, EntityId target) => Moves(ctx, target) || !Moves(ctx, caster);

    private static bool Moves(in NativeContext ctx, EntityId who) =>
        ctx.TryRead<Walk>(who, out _) || ctx.TryRead<Tree>(who, out var tree) && ctx.TryRead<Walk>(new EntityId(tree.Root), out _);

    // Written by hand, not Kiln's generated Ecs types: a mod with those carries a stamp of their layout, and Kiln refuses it at load once a game
    // update changes one. Kiln reads as many bytes as these say, from the component's start, and answers "no" when it is shorter.

    /// <summary>The first byte of Movement: only whether it is there matters.</summary>
    [StructLayout(LayoutKind.Sequential, Size = 1)]
    private struct Walk : IGameComponent<Walk>
    {
        public static uint Hash => 0x847982FEu;
        public static string Name => "Movement";
        public static string QualifiedName => "keen::ecs::Movement";
        public static int Size => 1;
        public static ulong Layout => 0;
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
