// SPDX-License-Identifier: MIT
using System.Diagnostics.CodeAnalysis;
using Kiln;

namespace MoreSpells;

// Server tick thread only. Build.Dig also removes building blocks. A sliced transform can leave them alone,
// cut a shallow bowl and roll back if the player loses creative mode or the area becomes protected.
internal static class OrbitalCrater
{
    internal const double Radius = 20, Depth = 10, SearRadius = 6, SearDepth = 3;
    private const double Crown = 4, SearCrown = 1.5; // clear some rising ground, tapering to zero at the rim
    // The 32.37 public VoxelGrid reports X/Z only. The game's level-six grid is 8192 half-metre cells high.
    private const double Cell = 0.5;
    private const int Height = 8192;

    // A refusal is a key of i18n/en.json ("" when there is none), said in the caster's language (src/Texts.cs).
    internal static bool CanCarve(EntityId actor, WorldPosition target, out ChatLine reason)
    {
        try
        {
            var refusal = Check(Players.Find(actor), target, out _, out _);
            reason = new ChatLine(refusal);
            return refusal.Length == 0;
        }
        catch (Exception e)
        {
            reason = new ChatLine("orbital/check-failed", e.Message);
            return false;
        }
    }

    // Each phase has a separate journal entry. A successful return means queued. The caller tracks
    // Completed (including rollback) and Progress.CellsChanged and cancels the job on teardown.
    internal static bool TryStart(EntityId actor, WorldPosition target, bool final,
        [NotNullWhen(true)] out BuildJob? job, out ChatLine reason)
    {
        job = null;
        reason = default;
        try
        {
            var caster = Players.Find(actor);
            var refused = Check(caster, target, out var origin, out var full);
            reason = new ChatLine(refused);
            if (refused.Length != 0) return false;
            var box = final ? full : Bounds(origin, target, false);
            BuildJob? queued = null;
            long checkedOffset = -1;
            Voxel Edit(CellPos cell, Voxel before)
            {
                // The SDK calls the kernel on the tick thread and advances Progress after each slice.
                // Throwing aborts before the write and rolls the previous slices back through Kiln.
                var offset = queued!.Progress.CellsProcessed;
                if (checkedOffset != offset)
                {
                    var refusal = Protection(Players.Find(actor), target, full, caster);
                    // the job's reason, which the caster reads after "The terrain edit stopped.": English, as Kiln's own reasons
                    if (refusal.Length != 0) throw new InvalidOperationException(Texts.Get(Texts.En, refusal));
                    checkedOffset = offset;
                }
                return Cut(origin, target, final, cell, before);
            }
            queued = Build.StartJob(box, Edit, Options(actor, final));
            job = queued;
            return true;
        }
        catch (Exception e)
        {
            reason = new ChatLine("orbital/start-failed", e.Message);
            return false;
        }
    }

    internal static BuildOptions Options(EntityId actor, bool final) => new()
    {
        Actor = actor, Label = final ? "Orbital Strike crater" : "Orbital Strike sear",
        // Match the spell digs' normal game save rule. No new persistent regions or base overrides.
        Flags = BuildFlags.RespectZones | BuildFlags.GameSave,
        LoadTimeout = TimeSpan.FromSeconds(2), CellsPerTick = 8192, MillisecondsPerTick = 1.5
    };

    private static string Check(Player? caster, WorldPosition target, out WorldPosition origin, out CellBox full)
    {
        origin = default;
        full = default;
        if (!Build.Available || !Build.JobsAvailable || Build.Status is not { World: true, Read: true, Write: true }
            || Build.Grid is not { } grid)
            return "orbital/no-terrain";
        if (!TryBounds(grid, target, out full)) return "orbital/off-grid";
        origin = grid.Origin;
        var refusal = Protection(caster, target, full);
        if (refusal.Length != 0) return refusal;
        return Build.IsLoaded(full) ? "" : "orbital/unloaded";
    }

    /// <summary>Waits until the ground under the whole crater is loaded; <see cref="CanCarve"/> says when it is not.</summary>
    internal static async Task Load(WorldPosition target, TimeSpan patience)
    {
        if (Build.Available && Build.Grid is { } grid && TryBounds(grid, target, out var full)) await Build.Load(full, patience);
    }

    internal static void KeepLoaded(WorldPosition target)
    {
        if (Build.Grid is { } grid && TryBounds(grid, target, out var full)) Build.IsLoaded(full);
    }

    // A connection can leave and its slot can be reused during a job. Only the original player can finish it.
    // Creative mode is checked separately. Build does not enforce the game's EditWorld group permission.
    internal static bool CanEdit(Player player, EntityId host, Player? original = null) =>
        player.InGame && !player.Entity.IsNone
        && (original is null || (player.Entity == original.Entity && player.Handle == original.Handle
            && player.JoinedStep == original.JoinedStep))
        && (player.Entity == host || (player.PermissionsKnown && player.Can(PlayerPermissions.EditWorld)));

    // Even the smaller sear needs clearance for the entire detonation. The altar guard ignores height, like
    // Disintegrate. Read fresh base data for each slice. Build also checks every write.
    private static string Protection(Player? player, WorldPosition target, CellBox full, Player? original = null)
    {
        if (player is null || !Creative.IsOn(player.Entity)) return "orbital/needs-creative";
        var actor = player.Entity;
        // Same local-host check as Kiln's creative menu. A dedicated server has no local host.
        var host = Client.Available && Client.IsHosting && Client.HasLocalPlayer ? Client.LocalPlayer : default;
        if (!CanEdit(player, host, original)) return "orbital/no-permission";
        if (!Build.Available || !Bases.Available || !Capabilities.Is("build.zones") || !ClearOfBases(target, Bases.All, Build.Bases))
            return "orbital/near-base";
        if (!Build.PlacementAvailable || !Gameplay.Available) return "orbital/no-protection-check";
        var min = Build.CornerOf(full.Min);
        var max = Build.CornerOf(full.End);
        // NoBuildStrict is the game's temporary item-placement exclusion around each NPC,
        // including hostile targets. Keep the map exclusions and all actual edit protections.
        if (!TerrainAllowed(Build.CheckPlacementZones(min, max, min, max)))
            return "orbital/no-build-zone";
        // The bowl fits inside the radius sphere. Include a full cell diagonal for partly cut edge cells.
        const double reach = Radius + 2 * Cell;
        if (Gameplay.IsDeniedInSphere(actor, target, reach, GameplayActions.Terraform, out _)
            || Gameplay.IsDeniedInSphere(actor, target, reach, GameplayActions.Build, out _))
            return "orbital/protected";
        return "";
    }

    internal static bool TerrainAllowed(PlacementZones zones) =>
        (zones & ~PlacementZones.NoBuildStrict) == PlacementZones.None;

    internal static bool ClearOfBases(WorldPosition target, IReadOnlyList<BaseInfo>? bases, IReadOnlyList<PlayerBase>? zones)
    {
        // Bases.All includes merged altar boxes. Build.Bases includes individual zones (also abandoned ones),
        // returns at most 64 records, and can return an empty list on read failure. Refuse ambiguous data.
        if (bases is null || zones is null || zones.Count >= 64 || zones.Count < bases.Count || !Finite(target)) return false;
        const double margin = Radius + DamageSpells.BaseMargin + Cell;
        bool Clear(double x0, double z0, double x1, double z1) =>
            x0 < x1 && z0 < z1 && (target.X < x0 - margin || target.X > x1 + margin
                || target.Z < z0 - margin || target.Z > z1 + margin);
        for (var i = 0; i < bases.Count; i++)
        {
            var b = bases[i];
            if (b.Index != i || !Finite(b.Min) || !Finite(b.Max)
                || !Clear(b.Min.X, b.Min.Z, b.Max.X, b.Max.Z)) return false;
        }
        foreach (var b in zones)
        {
            var c = b.Center;
            var h = b.Half;
            if (!Finite(c) || !float.IsFinite(h.X) || !float.IsFinite(h.Z)
                || !Clear(c.X - h.X, c.Z - h.Z, c.X + h.X, c.Z + h.Z)) return false;
        }
        return true;
    }

    private static bool Finite(WorldPosition p) => double.IsFinite(p.X) && double.IsFinite(p.Y) && double.IsFinite(p.Z);

    // A valid crater can be closer than 85 m to the ceiling. Never ask the voxel reader for
    // cells above the grid. Keep the entire in-world path, including the last cell at the top.
    internal static CellBox SkyColumn(CellBox beam) =>
        beam with { SizeY = Math.Min(beam.SizeY, Height - beam.Y) };

    internal static bool TryBounds(VoxelGrid grid, WorldPosition target, out CellBox full)
    {
        full = default;
        var o = grid.Origin;
        if (grid.CellSize != Cell || !Finite(target) || !Finite(o)
            || target.X - o.X < Radius || target.X - o.X > grid.SizeX - Radius
            || target.Z - o.Z < Radius || target.Z - o.Z > grid.SizeZ - Radius
            || target.Y - o.Y < Depth || target.Y - o.Y > Height * Cell - Crown) return false;
        full = Bounds(o, target, true);
        return true;
    }

    // At most 81 x 29 x 81 cells from the half-open world bounds, including any fractional edge cells.
    private static CellBox Bounds(WorldPosition origin, WorldPosition target, bool final)
    {
        var radius = final ? Radius : SearRadius;
        double x = target.X - origin.X, y = target.Y - origin.Y, z = target.Z - origin.Z;
        static int Low(double m) => (int)Math.Floor(m / Cell);
        static int High(double m) => (int)Math.Ceiling(m / Cell) - 1;
        return CellBox.FromCorners(new(Low(x - radius), Low(y - (final ? Depth : SearDepth)), Low(z - radius)),
            new(High(x + radius), High(y + (final ? Crown : SearCrown)), High(z + radius)));
    }

    // A paraboloid below the aim point. Fractional boundary fill keeps the slope smooth. Never add matter,
    // mine building materials (including unpainted blocks with fill zero), remove props or touch inventories.
    internal static Voxel Cut(WorldPosition origin, WorldPosition target, bool final, CellPos cell, Voxel before)
    {
        if (before.IsBuilding || before.IsAir || before.Material == 0) return before;
        double x = origin.X + (cell.X + 0.5) * Cell - target.X, z = origin.Z + (cell.Z + 0.5) * Cell - target.Z;
        var radius = final ? Radius : SearRadius;
        var profile = 1 - (x * x + z * z) / (radius * radius);
        if (profile <= 0) return before;
        var y = origin.Y + cell.Y * Cell - target.Y;
        var bottom = Math.Max(y, -(final ? Depth : SearDepth) * profile);
        var top = Math.Min(y + Cell, (final ? Crown : SearCrown) * profile);
        if (bottom >= top) return before;
        var fill = (byte)Math.Clamp(Math.Round((1 - (top - bottom) / Cell) * 255), 0, 255);
        return fill < before.Fill ? Voxel.Of(before.Material, fill) : before;
    }
}
