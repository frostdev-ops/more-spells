// SPDX-License-Identifier: MIT
// Tests of the jump's look (src/Impacts/BlinkLooks.cs): the caster's camera rush and the streak everyone sees. All but the last run offline
// too (tests/Program.cs): the rush's keys (where the view starts and ends, its turn, its time per spell, the wider lens at its middle), the
// note on the wire, the streak's pieces and that its look (blocks/impacts.json) fits them. The last needs the game's content: the look is
// loaded and the channel is open. None of them can see a camera move on screen or a streak drawn: a game client confirms those.
using System;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using Kiln;
using Kiln.Testing;
using Assert = Kiln.Testing.Assert;

namespace MoreSpells;

public sealed class BlinkLookTests
{
    private const string Mod = "more-spells";

    // A caster on a slope, jumping 23.6 m up and across; their view 3 m behind and 2.5 m over the feet, turned and looking a little down.
    private static readonly WorldPosition From = new(100, 40, -20), To = new(118, 43, -5);
    private static readonly Quaternion Turn = Quaternion.Normalize(Quaternion.CreateFromYawPitchRoll(0.7f, -0.2f, 0));
    private static readonly CameraPose View = new(new WorldPosition(97.5, 42.5, -21.5), Turn);

    private static double Distance(WorldPosition a, WorldPosition b) => a.DistanceTo(b);
    private static WorldPosition Moved(WorldPosition p, WorldPosition from, WorldPosition to, double share = 1) =>
        new(p.X + (to.X - from.X) * share, p.Y + (to.Y - from.Y) * share, p.Z + (to.Z - from.Z) * share);

    /// <summary>Blink and Eternal Blink rush the view for 0.3 s, Dimension Door (both versions) for 0.5 s: keys from 0 to that time, a
    /// key at least every 20 ms, both blends inside it, and nothing but the picture changes.</summary>
    [KilnTest]
    public void Each_jump_rushes_the_view_for_its_own_time()
    {
        Assert.Equal(300, BlinkLooks.RushMs(CoreSpells.BlinkJump), "Blink and Eternal Blink: 0.3 s");
        Assert.Equal(500, BlinkLooks.RushMs(CoreSpells.DoorJump), "Dimension Door: 0.5 s");
        foreach (var spell in CoreSpells.Jumps)
        {
            var ms = BlinkLooks.RushMs(spell);
            var rush = Assert.NotNull(BlinkLooks.RushRequest(View, 70, From, To, ms), $"{spell.Name}: a rush");
            Assert.Equal(TimeSpan.FromMilliseconds(ms), rush.Duration, $"{spell.Name}: its time");
            Assert.True(rush.Mode is null && rush.Profile is null && rush.Shake is null && rush.Lens is null, $"{spell.Name}: a path and nothing else");
            Assert.Equal(CameraInputPolicy.VisualOnly, rush.InputPolicy, $"{spell.Name}: the aim and the input camera stay");
            var keys = Assert.NotNull(rush.Path, $"{spell.Name}: a path").Keys;
            Assert.Equal(TimeSpan.Zero, keys[0].At, $"{spell.Name}: the first key at the start");
            Assert.Equal(TimeSpan.FromMilliseconds(ms), keys[^1].At, $"{spell.Name}: the last key at the end");
            Assert.True(keys.Count <= 256, $"{spell.Name}: no more keys than Kiln takes");
            for (var i = 1; i < keys.Count; i++)
            {
                var step = keys[i].At - keys[i - 1].At;
                Assert.True(step > TimeSpan.Zero && step <= TimeSpan.FromMilliseconds(BlinkLooks.KeyEveryMs), $"{spell.Name}: key {i} follows soon after");
                Assert.Equal(0L, keys[i].At.Ticks % TimeSpan.TicksPerMillisecond, $"{spell.Name}: key {i} at a whole millisecond");
            }
            var blend = Assert.NotNull(rush.Blend, $"{spell.Name}: blends");
            Assert.True(blend.Out > TimeSpan.Zero && blend.In + blend.Out <= rush.Duration, $"{spell.Name}: it blends back into the game's view within its time");
        }
        Assert.Null(BlinkLooks.RushRequest(View, 70, From, To, 0), "no time, no rush");
        Assert.Null(BlinkLooks.RushRequest(View, 70, From, To, 60_000), "nor a minute of it");
        Assert.NotNull(BlinkLooks.RushRequest(View, 70, From, To, BlinkLooks.MinRushMs), "the shortest time still has room for both blends");
    }

    /// <summary>The rush starts at the view the player saw and ends where it would be after the jump: the same view moved by the jump,
    /// so it keeps its height over the character, turned the same way all along, slow at both ends. A frame drawn after the body moved
    /// starts it from where the view was before.</summary>
    [KilnTest]
    public void The_rush_slides_the_view_by_the_jump_and_keeps_its_turn()
    {
        var keys = Assert.NotNull(BlinkLooks.RushRequest(View, 70, From, To, BlinkLooks.BlinkRushMs)?.Path).Keys;
        Assert.InRange(Distance(keys[0].Pose.Position, View.Position), 0, 1e-6, "it starts at the view the player saw");
        var end = Moved(View.Position, From, To);
        Assert.InRange(Distance(keys[^1].Pose.Position, end), 0, 1e-6, "it ends at that view moved by the jump");
        Assert.InRange(keys[^1].Pose.Position.Y - To.Y, View.Position.Y - From.Y - 1e-6, View.Position.Y - From.Y + 1e-6,
            "at the view's own height over the feet");
        var length = Distance(From, To);
        var shares = keys.Select(k => Distance(k.Pose.Position, View.Position) / length).ToArray();
        foreach (var k in keys)
        {
            Assert.InRange(Math.Abs(Quaternion.Dot(k.Pose.Rotation, Turn)), 1 - 1e-5, 1 + 1e-5, $"turned as the player had it at {k.At.TotalMilliseconds} ms");
            // on the straight line from the view along the jump
            var share = Distance(k.Pose.Position, View.Position) / length;
            Assert.InRange(Distance(k.Pose.Position, Moved(View.Position, From, To, share)), 0, 1e-6, $"on the jump's line at {k.At.TotalMilliseconds} ms");
        }
        for (var i = 1; i < shares.Length; i++) Assert.True(shares[i] > shares[i - 1], $"key {i} goes on toward the landing");
        for (var i = 0; i < keys.Count; i++)
            Assert.InRange(shares[i], BlinkLooks.Ease(keys[i].At.TotalMilliseconds / BlinkLooks.BlinkRushMs) - 1e-6,
                BlinkLooks.Ease(keys[i].At.TotalMilliseconds / BlinkLooks.BlinkRushMs) + 1e-6, $"key {i} is as far as the ease says");
        Assert.InRange(BlinkLooks.Ease(0.5), 0.5 - 1e-9, 0.5 + 1e-9, "halfway at half time");
        var middle = shares.Length / 2;
        Assert.True(shares[1] - shares[0] < (shares[middle] - shares[middle - 1]) / 3, "it starts slow and is fastest in the middle");
        Assert.True(shares[^1] - shares[^2] < (shares[middle] - shares[middle - 1]) / 3, "and settles slowly");

        var late = new CameraPose(Moved(View.Position, From, To), Turn);
        Assert.InRange(Distance(BlinkLooks.RushStart(late, From, To).Position, View.Position), 0, 1e-6,
            "a frame drawn after the body moved: the rush starts where the view was before");
        Assert.InRange(Distance(BlinkLooks.RushStart(View, From, To).Position, View.Position), 0, 1e-9, "a frame from before: that one");
        Assert.Null(BlinkLooks.RushRequest(View, 70, From, Moved(From, From, To, 0.01), BlinkLooks.BlinkRushMs), "no rush for a jump of a few centimetres");
        Assert.Null(BlinkLooks.RushRequest(View, 70, From, new WorldPosition(double.NaN, 0, 0), BlinkLooks.BlinkRushMs), "nor to nowhere");
    }

    /// <summary>The lens widens smoothly by a quarter, most at the middle of the rush, and is the view's own at both ends; without a
    /// lens (camera.local_fov off, or a field of view Kiln can't take) the keys carry none.</summary>
    [KilnTest]
    public void The_rush_widens_the_view_by_a_quarter_at_its_middle()
    {
        Assert.InRange(BlinkLooks.FovAt(70, 0), 69.999, 70.001, "the view's own lens at the start");
        Assert.InRange(BlinkLooks.FovAt(70, 1), 69.999, 70.001, "and at the end");
        Assert.InRange(BlinkLooks.FovAt(70, 0.5) / 70, 1.2, 1.3, "20 to 30 % wider at the middle");
        Assert.InRange(BlinkLooks.FovAt(70, 0.3), BlinkLooks.FovAt(70, 0.7) - 1e-4, BlinkLooks.FovAt(70, 0.7) + 1e-4, "as wide on the way in as on the way out");
        for (var i = 1; i <= 100; i++)
        {
            double u = i / 100.0, before = (i - 1) / 100.0;
            if (u <= 0.5) Assert.True(BlinkLooks.FovAt(70, u) >= BlinkLooks.FovAt(70, before), $"widens up to the middle ({u})");
            else Assert.True(BlinkLooks.FovAt(70, u) <= BlinkLooks.FovAt(70, before), $"and narrows after ({u})");
        }
        Assert.True(BlinkLooks.Widen(0.02) < 0.01 && BlinkLooks.Widen(0.98) < 0.01, "no jolt at either end: it eases in and out");
        Assert.True(BlinkLooks.FovAt(170, 0.5) <= 179, "never past what Kiln takes");

        foreach (var spell in CoreSpells.Jumps)
        {
            var keys = Assert.NotNull(BlinkLooks.RushRequest(View, 70, From, To, BlinkLooks.RushMs(spell))?.Path).Keys;
            Assert.True(keys.All(k => k.FieldOfViewDegrees is not null), $"{spell.Name}: every key has a lens");
            var lenses = keys.Select(k => k.FieldOfViewDegrees ?? 0).ToArray();
            Assert.InRange(lenses[0], 69.999, 70.001, $"{spell.Name}: the view's own lens first");
            Assert.InRange(lenses[^1], 69.999, 70.001, $"{spell.Name}: and last");
            var widest = Array.IndexOf(lenses, lenses.Max());
            Assert.InRange(keys[widest].At.TotalMilliseconds / BlinkLooks.RushMs(spell), 0.45, 0.55, $"{spell.Name}: widest in the middle");
            Assert.InRange(lenses[widest] / 70, 1.2, 1.3, $"{spell.Name}: a quarter wider there");
        }
        foreach (var fov in new float?[] { null, float.NaN, 0, 200 })
            Assert.True(Assert.NotNull(BlinkLooks.RushRequest(View, fov, From, To, BlinkLooks.BlinkRushMs)?.Path).Keys.All(k => k.FieldOfViewDegrees is null),
                $"no lens keys for a field of view of {fov?.ToString() ?? "none"}");
    }

    /// <summary>The streak runs at waist height from where the caster stood to where they landed: 5 m pieces turned along it that meet,
    /// five for Blink's 25 m, and Dimension Door's 120 m (with the slope's slack) still within the most it may have.</summary>
    [KilnTest]
    public void The_streak_runs_from_where_they_stood_to_where_they_landed()
    {
        var feet = new WorldPosition(0, 50, 0);
        var (start, end) = BlinkLooks.StreakEnds(feet, new WorldPosition(25, 50, 0));
        Assert.InRange(start.Y - 50, BlinkLooks.StreakHeight - 1e-4, BlinkLooks.StreakHeight + 1e-4, "it leaves at the waist");
        Assert.InRange(end.Y - 50, BlinkLooks.StreakHeight - 1e-4, BlinkLooks.StreakHeight + 1e-4, "and arrives at the waist");
        var blink = BlinkLooks.StreakPieces(feet, new WorldPosition(25, 50, 0));
        Assert.Equal(5, blink.Count, "Blink's 25 m: five 5 m pieces");
        Assert.True(Vector3.Distance(blink[0].Mid, new Vector3(2.5f, 51.1f, 0)) < 0.01f, "the first piece starts where they stood");
        Assert.True(Vector3.Distance(blink[^1].Mid, new Vector3(22.5f, 51.1f, 0)) < 0.01f, "the last ends where they landed");
        Assert.True(Vector3.Distance(Vector3.Transform(Vector3.UnitY, blink[0].Turn), Vector3.UnitX) < 0.01f, "each piece's up runs along the jump");

        Assert.True(BlinkLooks.MaxStreakPieces * BlinkLooks.StreakPieceLength >= CoreSpells.DoorRange + CoreSpells.Slack,
            "the most pieces cover Dimension Door's farthest landing");
        // the farthest a Dimension Door may land: its 120 m and the slope's slack
        var landing = new WorldPosition((CoreSpells.DoorRange + CoreSpells.Slack) * 0.8, 50, (CoreSpells.DoorRange + CoreSpells.Slack) * 0.6);
        var door = BlinkLooks.StreakPieces(feet, landing);
        var (a, b) = BlinkLooks.StreakEnds(feet, landing);
        var length = Vector3.Distance(a, b);
        Assert.True(door.Count <= BlinkLooks.MaxStreakPieces, $"Dimension Door: {door.Count} pieces, within the budget");
        for (var i = 1; i < door.Count; i++)
            Assert.True(Vector3.Distance(door[i].Mid, door[i - 1].Mid) <= BlinkLooks.StreakPieceLength + 1e-3f, $"piece {i} meets the one before");
        Assert.True(Vector3.Distance(door[0].Mid, a) <= BlinkLooks.StreakPieceLength / 2 + 1e-3f && Vector3.Distance(door[^1].Mid, b) <= BlinkLooks.StreakPieceLength / 2 + 1e-3f,
            $"it covers the whole {length:F1} m");
        Assert.Equal(0, BlinkLooks.StreakPieces(feet, feet).Count, "no streak for no jump");
    }

    /// <summary>What the server tells the caster's game arrives as it was sent.</summary>
    [KilnTest]
    public void The_rush_note_crosses_the_wire_unchanged()
    {
        var note = new RushNote(42, BlinkLooks.DoorRushMs, new WorldPosition(1234.5, -12.25, 9876.125), new WorldPosition(1354.75, -9.5, 9880));
        var w = new NetWriter();
        note.Encode(w);
        var r = new NetReader(w.ToArray());
        Assert.Equal(note, RushNote.Decode(ref r), "the note");
        var off = new RushOff(42);
        w = new NetWriter();
        off.Encode(w);
        r = new NetReader(w.ToArray());
        Assert.Equal(off, RushOff.Decode(ref r), "the end of a rush");
    }

    /// <summary>The streak's look (blocks/impacts.json, passed in offline) fits its pieces: every emitter spreads along a box as long as a
    /// piece, every particle is gone within 0.8 s, and Dimension Door's longest streak stays within 800 particles.</summary>
    public static void The_streak_look_fits_its_pieces(string impactsJson)
    {
        using var doc = JsonDocument.Parse(impactsJson, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        var particles = doc.RootElement.GetProperty("vfx").GetProperty("blink-streak").GetProperty("particles").EnumerateArray().ToArray();
        Assert.True(particles.Length > 0, "the streak has particles");
        var perPiece = 0;
        foreach (var p in particles)
        {
            var box = p.GetProperty("shape").GetProperty("box");
            Assert.InRange(box[1].GetDouble(), BlinkLooks.StreakPieceLength - 1e-6, BlinkLooks.StreakPieceLength + 1e-6, "each emitter spans a piece");
            var life = p.GetProperty("lifetime");
            var longest = life.ValueKind == JsonValueKind.Array ? life.EnumerateArray().Max(v => v.GetDouble()) : life.GetDouble();
            Assert.True(longest <= 0.8, $"gone within 0.8 s ({longest} s)");
            perPiece += p.GetProperty("burst").GetInt32();
        }
        Assert.True(perPiece * BlinkLooks.MaxStreakPieces <= 800, $"{perPiece} a piece: at most {perPiece * BlinkLooks.MaxStreakPieces} for the longest streak");
    }

    /// <summary>In the game: the streak's look is the mod's, and the channel that tells a joined caster's game of its jump is open.
    /// Skipped without the game's content.</summary>
    [KilnTest]
    public void The_streak_look_and_the_jump_channel_are_loaded()
    {
        if (!Content.Available || !Content.Ready) { Assert.Skip("no content registry here"); return; }
        Assert.NotNull(Blocks.Find("blink-streak", Mod) as BlockHandle<VfxBlock>, "the streak's look");
        if (!Network.Available) return;   // no kiln.net here: only the host's own player gets the rush
        Assert.True(Network.Channels.Any(c => c.Name == BlinkLooks.Channel), $"{BlinkLooks.Channel} is open");
    }
}
