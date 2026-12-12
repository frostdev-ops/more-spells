// SPDX-License-Identifier: MIT
using Kiln;

namespace MoreSpells;

// Placement ignores creatures. Only a checked ring can be remembered across a staff release.
// When the cursor is missing, the jump still has to validate the live terrain and footing.
internal static class GroundAim
{
    internal static AimTarget? At(EntityId caster, double range)
    {
        try { return Players.GroundAimPoint(caster, range); }
        catch (KilnUnavailableException) { return null; }
    }

    internal static WorldPosition? Marker(AimTarget? aim) =>
        aim is { Kind: AimTargetKind.Reticle } ? aim.Position : null;

    internal static bool Accepts(AimTargetKind kind, bool needsSurface) =>
        kind is AimTargetKind.Surface or AimTargetKind.Reticle || (!needsSurface && kind == AimTargetKind.Ground);
}
