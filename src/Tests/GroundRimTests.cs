// SPDX-License-Identifier: MIT
using Kiln;
using Kiln.Testing;
using Assert = Kiln.Testing.Assert;

namespace MoreSpells;

public sealed class GroundRimTests
{
    [KilnTest]
    public void Perimeters_project_independently_and_skip_missing_or_buried_surfaces()
    {
        var center = new WorldPosition(3057.25, 775, 1320.5);
        foreach (double r in new[] { 2.5, 4, 4.5, 5, 6, 15, OrbitalCrater.Radius })
        {
            var n = GroundRim.Count(r);
            Assert.True(n is >= 8 and <= 20 && n % 4 == 0);
            var points = new HashSet<WorldPosition>();
            for (var i = 0; i < n; ++i)
            {
                var sample = GroundRim.Sample(center, r, i);
                Assert.True(points.Add(sample) && Math.Abs(center.DistanceTo(sample) - r) < 1e-6);
                var onSlope = sample with { Y = center.Y + (sample.X - center.X) * 0.2 };
                Assert.True(GroundRim.Surface(new(true, null, new(onSlope, 1.5, 1, 1))) == onSlope);
            }
            Assert.True(Math.Abs(GroundRim.Sample(center, r, 0).DistanceTo(GroundRim.Sample(center, r, 2)) - 2 * r) < 1e-6);
        }
        Assert.True(GroundRim.Surface(new(true, null, null)) is null, "no surface under the ledge");
        Assert.True(GroundRim.Surface(new(true, null, new(center, 0, 1, 1))) is null, "started inside a voxel");
        Assert.True(GroundRim.Surface(new(false, "NotLoaded", new(center, 1, 1, 1))) is null, "unreliable hit");
    }

    [KilnTest]
    public void Only_a_zone_that_stays_where_it_is_gets_a_rim()
    {
        var z = new ZoneBlock { Seconds = 20, Effects = [], Radius = 5 };
        Assert.True(GroundRim.Stationary(z), "also with no look of its own in the block");
        Assert.True(GroundRim.Stationary(z with { Vfx = new VfxRef("storm") { Loop = true } }), "or a looping one");
        Assert.True(!GroundRim.Stationary(z with { FollowsCaster = true }));
        Assert.True(!GroundRim.Stationary(z with { Moves = new ZoneMotion() }));
        Assert.True(!GroundRim.Stationary(z with { Shape = AreaShape.Line }));
    }

    [KilnTest]
    public void A_rim_takes_the_tint_of_its_look_and_todays_without_one()
    {
        Assert.Equal(0xa58bffffu, GroundRim.TintOf("slow", "#a58bff")!.Value);
        Assert.Equal(0xffb363ffu, GroundRim.TintOf("slow", null)!.Value);
        Assert.Equal(0xffb363ffu, GroundRim.TintOf("slow", "violet")!.Value);
        Assert.True(GroundRim.TintOf("fire-darts", "#ff7a2e") is null, "no ground field, no rim");
    }

    [KilnTest]
    public void Every_ground_field_stays_where_it_is_placed()
    {
        Assert.NotNull(Blocks.Find("ground-rim", "more-spells") as VfxBlockHandle);
        foreach (var spell in GroundRim.Spells)
        {
            var zone = (Blocks.Find(spell, "more-spells") as SpellHandle)?.Block.Delivery as ZoneBlock;
            Assert.True(zone is not null && GroundRim.Stationary(zone), spell);
            Assert.True(zone!.Radius is >= 2.5f and <= 15f && zone.Seconds is >= 0.5f and <= 20f, spell);
        }
        Assert.Equal(13, GroundRim.Spells.Count());
    }
}
