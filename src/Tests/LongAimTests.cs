// SPDX-License-Identifier: MIT
using System.Numerics;
using Kiln;
using Kiln.Testing;
using Assert = Kiln.Testing.Assert;

namespace MoreSpells;

public sealed class LongAimTests
{
    private static readonly WorldPosition Start = new(3000, 900, 1500);
    private static readonly Vector3 East = Vector3.UnitX;

    // A wall at X = Start + metres; the land from X = Start + loaded on is not loaded.
    private static Func<WorldPosition, WorldPosition, VoxelRayResult> World(double wall, Func<double> loaded) => (a, b) =>
    {
        double from = a.X - Start.X, to = b.X - Start.X;
        Assert.True(to - from is > 0 and <= Queries.MaxRayLength, "a ray Kiln takes");
        if (to > loaded()) return new VoxelRayResult(false, "NotLoaded", null);
        return new VoxelRayResult(true, null, from <= wall && wall <= to ? new VoxelRayHit(Start with { X = Start.X + wall }, wall - from, 19, default) : null);
    };

    private static (LongAim.Found, WorldPosition)? Steps(double wall, double loaded, out int steps, out string? refused)
    {
        var pieces = LongAim.Pieces(Start, East, OrbitalStrike.Reach);
        var next = 0;
        refused = null;
        for (steps = 1; steps < 20; steps++)
            if (LongAim.Look(pieces, ref next, World(wall, () => loaded), out refused) is { } answer) return answer;
        return null;
    }

    [KilnTest]
    public void The_pieces_cover_the_whole_reach_without_a_gap()
    {
        var pieces = LongAim.Pieces(Start, Vector3.Normalize(new(1, -0.3f, 2)), OrbitalStrike.Reach);
        Assert.True(pieces[0].From == Start);
        for (var i = 1; i < pieces.Count; i++)
            Assert.True(pieces[i].From.DistanceTo(Start) < pieces[i - 1].To.DistanceTo(Start), "each starts before the last one ends");
        Assert.InRange(pieces[^1].To.DistanceTo(Start), OrbitalStrike.Reach - 0.01, OrbitalStrike.Reach + 0.01);
    }

    [KilnTest]
    public void It_finds_ground_at_any_distance_up_to_the_reach()
    {
        foreach (var wall in new[] { 2.0, 31, 47.9, 48, 48.4, 100, 191, 250, 399 })
        {
            var found = Steps(wall, 1000, out var steps, out _);
            Assert.True(found != null, $"{wall} m");
            var (what, at) = found!.Value;
            Assert.True(what == LongAim.Found.Ground && Math.Abs(at.X - Start.X - wall) < 1e-6, $"{wall} m");
            if (wall < LongAim.RaysPerStep * LongAim.Piece) Assert.Equal(1, steps, "near the caster in the same step");
        }
        Assert.True(Steps(405, 1000, out _, out _) is (LongAim.Found.Nothing, _), "past the reach");
    }

    [KilnTest]
    public void Land_that_is_not_loaded_is_waited_for_and_never_skipped()
    {
        Assert.True(Steps(300, 150, out _, out var refused) == null && refused == "NotLoaded", "ground may be in the missing land");
        var pieces = LongAim.Pieces(Start, East, OrbitalStrike.Reach);
        double loaded = 150;
        var next = 0;
        for (var step = 0; step < 5; step++) Assert.True(LongAim.Look(pieces, ref next, World(300, () => loaded), out _) == null);
        loaded = 1000;
        (LongAim.Found What, WorldPosition At)? found = null;
        for (var step = 0; step < 5 && found == null; step++) found = LongAim.Look(pieces, ref next, World(300, () => loaded), out _);
        Assert.True(found is { What: LongAim.Found.Ground } && Math.Abs(found.Value.At.X - Start.X - 300) < 1e-6);
        next = 0;
        Assert.True(LongAim.Look(pieces, ref next, (_, _) => new VoxelRayResult(false, "OutOfGrid", null), out _) is (LongAim.Found.Nothing, _), "the edge of the world");
    }

    [KilnTest]
    public void A_target_on_a_slope_or_a_cliff_goes_up_to_its_top()
    {
        Voxel[] Over(params (int From, int To, Voxel What)[] parts)
        {
            var cells = Enumerable.Repeat(Voxel.Of(19, 0), 219).ToArray();
            foreach (var (from, to, what) in parts) Array.Fill(cells, what, from, to - from + 1);
            return cells;
        }
        var (rock, sliver, wall) = (Voxel.Of(2), Voxel.Of(2, 4), Voxel.Of(255));
        Assert.Equal(0.0, LongAim.Climb(Over()), "open sky");
        Assert.Equal(1.5, LongAim.Climb(Over((0, 0, sliver))), "the slope's own next cell");
        Assert.Equal(5.5, LongAim.Climb(Over((0, 8, rock))), "a cliff");
        Assert.Equal(5.5, LongAim.Climb(Over((0, 3, rock), (6, 8, rock))), "with a step in it");
        Assert.Equal(0.0, LongAim.Climb(Over((19, 51, rock))), "an overhang is no slope");
        Assert.Equal(1.5, LongAim.Climb(Over((0, 0, rock), (30, 40, rock))), "up the slope, then the overhang is refused");
        Assert.Equal(0.0, LongAim.Climb(Over((0, 5, wall))), "never up a building");
        Assert.Equal(0.0, LongAim.Climb(Over((0, 3, rock), (4, 9, wall))), "nor onto one");
        Assert.True(LongAim.Climb(Over((0, 200, rock))) > LongAim.MostClimb, "deep inside a mountain");
    }

    [KilnTest]
    public void The_aim_starts_beside_the_caster_not_behind_them()
    {
        var chest = Start with { Y = Start.Y + 1.5 };
        var camera = new WorldPosition(Start.X - 4, Start.Y + 2.5, Start.Z + 0.5);
        Assert.InRange(LongAim.StartOf(camera, East, chest).X, Start.X - 1e-3, Start.X + 1e-3);
        Assert.True(LongAim.StartOf(camera, -East, chest) == camera, "never behind the camera");
    }
}
