// SPDX-License-Identifier: MIT
using Kiln;

namespace MoreSpells;

// Keep the 32.37 assembly usable on both hosts. Combat aim deliberately stops
// at a creature even if the visible cursor is on open ground behind it.
internal static class GroundAim
{
    private static readonly Func<EntityId, double, AimTarget?>? GroundOnly =
        typeof(Players).GetMethod("GroundAimPoint", [typeof(EntityId), typeof(double)])
            ?.CreateDelegate<Func<EntityId, double, AimTarget?>>();

    internal static AimTarget? At(EntityId caster, double range)
    {
        // A failed checked read is final. Never fill it in with combat aim.
        if (GroundOnly != null) return GroundOnly(caster, range);
        if (!Capabilities.Is("players.aim") || !Capabilities.Is("players.positions") ||
            !Capabilities.Is("queries.voxel_ray")) return null;
        return Resolve(Players.AimPoint(caster, range), range, Trace);
    }

    internal static AimTarget? Resolve(AimTarget? aim, double range,
        Func<WorldPosition, WorldPosition, AimTarget, AimTarget?> trace)
    {
        if (aim is not { Kind: AimTargetKind.Entity }) return aim;
        // 32.37 has already discarded the cursor in this case. Reconstruct the
        // view ray from the camera at chest depth, without the capsule test.
        var c = aim.Aim;
        var d = c.Direction;
        var offset = Math.Max(0, (aim.From.X - c.Origin.X) * d.X +
            (aim.From.Y - c.Origin.Y) * d.Y + (aim.From.Z - c.Origin.Z) * d.Z);
        return trace(c.At(offset), c.At(offset + range), aim);
    }

    private static AimTarget? Trace(WorldPosition start, WorldPosition end, AimTarget view)
    {
        if (!Capabilities.Is("queries.voxel_ray")) return null;
        var ray = Queries.RaycastVoxels(start, end);
        if (!ray.Ok) return null;
        if (ray.Hit is { } hit)
            return new(hit.Position, AimTargetKind.Surface, view.From.DistanceTo(hit.Position), view.Aim, view.From);
        if (!Capabilities.Is("queries.ground")) return null;
        var ground = Queries.GroundBelow(end, 100);
        if (!ground.Ok || ground.Hit is not { } floor) return null;
        return new(floor.Position, AimTargetKind.Ground, view.From.DistanceTo(floor.Position), view.Aim, view.From);
    }

    internal static bool Accepts(AimTargetKind kind, bool needsSurface) =>
        kind is AimTargetKind.Surface or AimTargetKind.Reticle || (!needsSurface && kind == AimTargetKind.Ground);
}
