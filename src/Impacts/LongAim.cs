// SPDX-License-Identifier: MIT
using System.Numerics;
using Kiln;

namespace MoreSpells;

/// <summary>The first ground along a player's view, much further out than the game's aiming ring (it stops at 31 m, and a spell that
/// shows it lands there) or <see cref="Players.GroundAimPoint"/> (200 m). A server keeps only the land around players and bases loaded, so
/// this looks along the view piece by piece and waits for the land that is missing. Server tick thread.</summary>
internal static class LongAim
{
    /// <summary>One ray's length; its end overlaps the next one's start, so nothing falls between two.</summary>
    internal const double Piece = 48, Overlap = 0.5;
    /// <summary>Of the 64 rays a step that all mods share.</summary>
    internal const int RaysPerStep = 4;
    private const double Chest = 1.5;
    private const long AskEveryMs = 250;

    internal enum Found { Ground, Nothing, NotLoaded }

    /// <summary>Where the view starts for aiming: where it passes the player's chest, so a wall behind them is never the target.</summary>
    internal static (WorldPosition Start, Vector3 Direction)? ViewOf(EntityId who) =>
        PlayerStates.AimOf(who) is { } aim && Players.PositionOf(who) is { } feet
            ? (StartOf(aim.Origin, aim.Direction, OrbitalStrike.Above(feet, Chest)), aim.Direction) : null;

    internal static WorldPosition StartOf(WorldPosition camera, Vector3 d, WorldPosition chest) => Along(camera, d,
        Math.Max(0, (chest.X - camera.X) * d.X + (chest.Y - camera.Y) * d.Y + (chest.Z - camera.Z) * d.Z));

    internal static WorldPosition Along(WorldPosition from, Vector3 d, double metres) =>
        new(from.X + d.X * metres, from.Y + d.Y * metres, from.Z + d.Z * metres);

    /// <summary>The pieces of a view of <paramref name="reach"/> metres, nearest first.</summary>
    internal static List<(WorldPosition From, WorldPosition To)> Pieces(WorldPosition start, Vector3 d, double reach)
    {
        var list = new List<(WorldPosition, WorldPosition)>();
        for (double at = 0; at < reach; at += Piece)
            list.Add((Along(start, d, at), Along(start, d, Math.Min(at + Piece + Overlap, reach))));
        return list;
    }

    /// <summary>Goes along <paramref name="pieces"/> from <paramref name="next"/> on, at most <see cref="RaysPerStep"/> of them. Null: no
    /// answer yet, ask again next step; <paramref name="next"/> is the piece it stands at. A piece that is not known stops it: the first
    /// ground may be there.</summary>
    internal static (Found What, WorldPosition At)? Look(IReadOnlyList<(WorldPosition From, WorldPosition To)> pieces, ref int next,
        Func<WorldPosition, WorldPosition, VoxelRayResult> ray, out string? refused)
    {
        refused = null;
        for (var i = 0; i < RaysPerStep && next < pieces.Count; i++)
        {
            var seen = ray(pieces[next].From, pieces[next].To);
            if (!seen.Ok)
            {
                refused = seen.Reason;
                return refused == "OutOfGrid" ? (Found.Nothing, default) : null;   // past the edge of the world
            }
            if (seen.Hit is { } hit) return (Found.Ground, hit.Position);
            next++;
        }
        return next < pieces.Count ? null : (Found.Nothing, default);
    }

    /// <summary>The most a target goes up a slope or a cliff, in metres.</summary>
    internal const double MostClimb = 40;

    /// <summary>How far above a point on a slope or a cliff its top is, in metres: 0 when nothing stands right over it. What comes from the
    /// sky lands up there. <paramref name="over"/>: the half-metre cells from 1 m above the point on. Rock that hangs over open air is no
    /// slope, and a building is never a target: both stay for the sky check to refuse.</summary>
    internal static double Climb(Voxel[] over)
    {
        const int Gap = 3;   // cells: a step in the rock, not an overhang
        var top = -1;
        for (var i = 0; i < over.Length && i - top <= Gap; i++)
        {
            if (over[i].IsBuilding) return 0;
            if (!over[i].IsAir) top = i;
        }
        return top < 0 ? 0 : 1 + (top + 1) * 0.5;
    }

    /// <summary>The first ground along the view, waiting up to <paramref name="patience"/> for land that is not loaded. With the land
    /// loaded and the ground within <see cref="RaysPerStep"/> pieces the answer comes at once, in the same step.</summary>
    internal static async Task<(Found What, WorldPosition At)> Find(WorldPosition start, Vector3 direction, double reach,
        Scheduler scheduler, TimeSpan patience, Func<bool> wanted)
    {
        var pieces = Pieces(start, direction, reach);
        var next = 0;
        long until = Environment.TickCount64 + (long)patience.TotalMilliseconds, ask = 0;
        while (true)
        {
            if (Look(pieces, ref next, static (a, b) => Queries.RaycastVoxels(a, b), out var refused) is { } answer) return answer;
            var now = Environment.TickCount64;
            if (now > until) return (Found.NotLoaded, default);
            if (refused == "NotLoaded" && now >= ask)
            {
                ask = now + AskEveryMs;
                // asking whether a place is loaded makes the game load it: this piece and all behind it, so they arrive together
                for (var i = next; i < pieces.Count; i++) Build.IsLoaded(Build.BoxBetween(pieces[i].From, pieces[i].To));
            }
            await scheduler.NextTick();
            if (!wanted()) return (Found.Nothing, default);
        }
    }
}
