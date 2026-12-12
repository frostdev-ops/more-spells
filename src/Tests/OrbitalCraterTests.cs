// SPDX-License-Identifier: MIT
// Pure checks. These tests never queue an edit or touch the running world's terrain.
using Kiln;
using Kiln.Testing;
using Assert = Kiln.Testing.Assert;

namespace MoreSpells;

public sealed class OrbitalCraterTests
{
    private static readonly WorldPosition Target = new(100.25, 100, 100.25);
    private static readonly Voxel Soil = Voxel.Of(19);

    // Offsets from the centre column in half-metre cells. y = 0 is the first layer above ground.
    private static Voxel Cut(int x, int y, int z, bool final = true) =>
        OrbitalCrater.Cut(default, Target, final, new(200 + x, 200 + y, 200 + z), Soil);

    [KilnTest]
    public void Sear_and_detonation_have_distinct_depths_and_circular_rims()
    {
        Assert.True(Cut(0, -6, 0, false).IsAir, "3 m sear");
        Assert.Equal(Soil, Cut(0, -7, 0, false));
        Assert.Equal(Soil, Cut(12, -1, 0, false), "6 m sear rim");
        Assert.True(Cut(11, -1, 0, false).Fill < Soil.Fill);
        Assert.True(Cut(0, -20, 0).IsAir, "10 m crater");
        Assert.Equal(Soil, Cut(0, -21, 0));
        Assert.Equal(Soil, Cut(0, 8, 0), "overhead terrain");
        Assert.True(Cut(0, -1, 39).Fill < Soil.Fill);
        Assert.Equal(Soil, Cut(-40, -1, 0), "20 m rim");
        Assert.Equal(Soil, Cut(30, -1, 30), "corners of the job box are untouched");
        Assert.Equal(Voxel.Of(19, 64), Cut(10, -19, 0), "a quarter cell remains on this slope");
        Assert.Equal(Cut(10, -19, 0), Cut(0, -19, -10));
    }

    [KilnTest]
    public void Terrain_edits_preserve_blocks_air_and_partial_cells()
    {
        foreach (var v in new[] { Voxel.Air, Voxel.Of(19, 0), Voxel.Of(128, 0), Voxel.Of(128), Voxel.Of(255, 7) })
            Assert.Equal(v, OrbitalCrater.Cut(default, Target, true, new(200, 199, 200), v));
        var slope = new CellPos(210, 181, 200);
        var reduced = Voxel.Of(19, 12);
        Assert.Equal(reduced, OrbitalCrater.Cut(default, Target, true, slope, reduced), "never backfill");
        var once = OrbitalCrater.Cut(default, Target, true, slope, Soil);
        Assert.Equal(once, OrbitalCrater.Cut(default, Target, true, slope, once), "repeat does not deepen it");
    }

    [KilnTest]
    public void Full_crater_must_fit_the_world_before_either_phase()
    {
        var grid = new VoxelGrid(0.5, new(-100, -100, -100), 512, 512, 32, 6);
        Assert.True(OrbitalCrater.TryBounds(grid, Target with { Y = 100.125 }, out var full));
        Assert.Equal(new CellBox(360, 380, 360, 81, 29, 81), full);
        Assert.False(OrbitalCrater.TryBounds(grid, Target with { X = -80.01 }, out _));
        Assert.False(OrbitalCrater.TryBounds(grid, Target with { Z = 136.01 }, out _));
        Assert.False(OrbitalCrater.TryBounds(grid, Target with { Y = -90.01 }, out _));
        Assert.False(OrbitalCrater.TryBounds(grid, Target with { Y = 3992.01 }, out _));
        Assert.False(OrbitalCrater.TryBounds(grid, Target with { X = double.NaN }, out _));
        Assert.False(OrbitalCrater.TryBounds(grid, Target with { Z = double.PositiveInfinity }, out _));
        Assert.False(OrbitalCrater.TryBounds(grid with { CellSize = 0.125 }, Target, out _), "no unbounded work");
    }

    [KilnTest]
    public void Base_guard_covers_the_whole_rim_regardless_of_height()
    {
        var merged = new BaseInfo(default, 0, [], new(125, 500, 96), new(135, 510, 106), 0, 0, 1, 0);
        var zone = new PlayerBase(default, new(130, 505, 101), new(5, 5, 5), true);
        Assert.True(OrbitalCrater.ClearOfBases(Target, [], []));
        Assert.True(OrbitalCrater.ClearOfBases(Target, [merged], [zone]));
        Assert.False(OrbitalCrater.ClearOfBases(Target with { X = 100.5 }, [merged], [zone]), "edge plus clearance touches");
        Assert.False(OrbitalCrater.ClearOfBases(Target, [merged with { Min = new(119, 500, 96) }], [zone]), "merged footprint");
        Assert.False(OrbitalCrater.ClearOfBases(Target, [], [zone with { Center = new(101, -60, 125) }]), "abandoned altar below");
        Assert.False(OrbitalCrater.ClearOfBases(Target, null, []));
        Assert.False(OrbitalCrater.ClearOfBases(Target, [merged], []), "missing altar list");
        Assert.False(OrbitalCrater.ClearOfBases(Target, [merged with { Index = 1 }], [zone]), "skipped base");
        Assert.False(OrbitalCrater.ClearOfBases(Target, [], [zone with { Center = new(double.NaN, 505, 101) }]));
    }

    [KilnTest]
    public void Both_jobs_keep_protections_and_a_bounded_budget()
    {
        Assert.True(OrbitalCrater.TerrainAllowed(PlacementZones.None));
        Assert.True(OrbitalCrater.TerrainAllowed(PlacementZones.NoBuildStrict), "enemy in the blast");
        Assert.False(OrbitalCrater.TerrainAllowed(PlacementZones.NoBuild | PlacementZones.NoBuildStrict));
        Assert.False(OrbitalCrater.TerrainAllowed(PlacementZones.OutsidePlayableArea));
        var player = new EntityId(42);
        var caster = new Player { Entity = player, State = PlayerState.InGame, Handle = 61, JoinedStep = 3 };
        Assert.True(OrbitalCrater.CanEdit(caster, player), "the local host can edit without a group read");
        Assert.False(OrbitalCrater.CanEdit(caster, new EntityId(1)), "unknown rights on a guest");
        Assert.False(OrbitalCrater.CanEdit(caster with { PermissionsKnown = true }, default));
        var builder = caster with { PermissionsKnown = true, Permissions = PlayerPermissions.EditWorld };
        Assert.True(OrbitalCrater.CanEdit(builder, default, builder));
        Assert.False(OrbitalCrater.CanEdit(builder with { Permissions = PlayerPermissions.EditBase }, default, builder));
        Assert.False(OrbitalCrater.CanEdit(builder with { Handle = 125 }, default, builder), "slot reused");
        Assert.False(OrbitalCrater.CanEdit(builder with { State = PlayerState.Leaving }, default, builder));
        foreach (var final in new[] { false, true })
        {
            var options = OrbitalCrater.Options(player, final);
            Assert.Equal(player, options.Actor);
            Assert.Equal(BuildFlags.RespectZones | BuildFlags.GameSave, options.Flags);
            Assert.True(options.Journal);
            Assert.True(options.CellsPerTick is > 0 and <= 8192);
            Assert.True(options.MillisecondsPerTick is > 0 and <= 2);
        }
    }
}
