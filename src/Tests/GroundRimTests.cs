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
    public void Only_stationary_zone_carriers_start_a_bounded_rim()
    {
        var z = new ZoneBlock { Seconds = 20, Effects = [], Radius = 5, Vfx = new VfxRef("storm") };
        Assert.True(GroundRim.Stationary(z));
        Assert.True(!GroundRim.Stationary(z with { FollowsCaster = true }));
        Assert.True(!GroundRim.Stationary(z with { Moves = new ZoneMotion() }));
        Assert.True(!GroundRim.Stationary(z with { Shape = AreaShape.Line }));
        Assert.True(!GroundRim.Stationary(z with { VfxSpacing = 1 }));
        Assert.True(!GroundRim.Stationary(z with { Vfx = new VfxRef("storm") { Loop = true } }));

        var fx = Guid.NewGuid();
        var carrier = Guid.NewGuid();
        string Template(Guid id, Guid vfx, int life) => $$$"""
            {"guid":"{{{id}}}","fields":{"VfxComponentResource.vfx":"{{{vfx}}}","LifeTime.lifeTime":{{{life}}}}}
            """;
        var templates = string.Join(',', Template(Guid.NewGuid(), fx, 1), Template(Guid.NewGuid(), Guid.NewGuid(), 20),
            Template(carrier, fx, 20));
        var matches = GroundRim.Carriers("{\"templates\":[" + templates + "]}", fx, 20);
        Assert.True(matches.SequenceEqual([carrier]), "exclude both enemy impact flashes and unrelated carriers");
    }

    [KilnTest]
    public void Every_ground_field_has_one_registered_terrain_marker_carrier()
    {
        Assert.NotNull(Blocks.Find("ground-rim", "more-spells") as VfxBlockHandle);
        var carriers = GroundRim.Bind();
        Assert.Equal(12, carriers.Count, "stationary ground fields");
        foreach (var (id, field) in carriers)
        {
            Assert.NotNull(Content.Templates.Get(id), $"zone carrier {id}");
            Assert.True(field.Radius is >= 2.5 and <= 15 && field.Seconds is >= 0.5 and <= 20);
        }
    }
}
