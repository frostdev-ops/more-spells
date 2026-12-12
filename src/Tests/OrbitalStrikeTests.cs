// SPDX-License-Identifier: MIT
using Kiln;
using Kiln.Testing;
using Assert = Kiln.Testing.Assert;

namespace MoreSpells;

public sealed class OrbitalStrikeTests
{
    [KilnTest]
    public void Tremor_fades_with_distance_and_preserves_player_input()
    {
        foreach (var distance in new[] { double.NaN, double.PositiveInfinity, -1, 145, 200 })
            Assert.Null(OrbitalStrike.Tremor(distance, true));
        foreach (var impact in new[] { false, true })
        {
            float last = 1;
            foreach (double metres in new[] { 0, 25, 65, 90, 120, 144 })
            {
                var request = Assert.NotNull(OrbitalStrike.Tremor(metres, impact));
                var shake = request.Shake!;
                Assert.True(request.InputPolicy == CameraInputPolicy.VisualOnly && request.Priority < 0);
                Assert.True(request.Mode == null && request.Lens == null && request.Profile == null && request.Path == null);
                Assert.True(shake.AmplitudeMetres > 0 && shake.AmplitudeMetres < last);
                Assert.True(shake.Falloff <= request.Duration && request.Duration.TotalSeconds <= 1.2);
                last = shake.AmplitudeMetres;
            }
        }
        var beam = OrbitalStrike.Tremor(75, false)!.Shake!;
        var blast = OrbitalStrike.Tremor(75, true)!.Shake!;
        Assert.True(blast.AmplitudeMetres > 3 * beam.AmplitudeMetres && blast.FrequencyHz < beam.FrequencyHz);
    }

    [KilnTest]
    public void Sky_requires_every_in_world_cell_to_be_loaded_and_clear()
    {
        // A clear 110 m beam at the lab target, where the collision ray reported NotLoaded.
        var normal = new CellBox(7437, 2187, 2894, 1, 219, 1);
        Assert.Equal(normal, OrbitalCrater.SkyColumn(normal));
        Assert.True(OrbitalStrike.SkyRefusal(normal, new Voxel[219]) == null);
        Assert.True(OrbitalStrike.SkyRefusal(normal, null) != null, "unloaded tile");
        Assert.True(OrbitalStrike.SkyRefusal(normal, new Voxel[218]) != null, "partial read");

        // The highest permitted crater starts the sky check at 4093 m. Include cell 8191.
        var high = OrbitalCrater.SkyColumn(normal with { Y = 8186 });
        Assert.Equal(normal with { Y = 8186, SizeY = 6 }, high);
        var sky = new Voxel[6];
        sky[0] = Voxel.Of(19, 0);
        Assert.True(OrbitalStrike.SkyRefusal(high, sky) == null, "air next to terrain");
        foreach (var block in new[] { Voxel.Of(19, 1), Voxel.Of(128, 0), Voxel.Of(255) })
        {
            sky[^1] = block;
            Assert.True(OrbitalStrike.SkyRefusal(high, sky) != null, "blocked at the ceiling");
        }
    }

    [KilnTest]
    public void Rockfall_follows_the_blast_and_returns_outside_the_crater()
    {
        Assert.Equal(2250, OrbitalStrike.BeamMs);
        Assert.Equal(4350, OrbitalStrike.PulseMs);
        Assert.Equal(6900, OrbitalStrike.ImpactMs);
        Assert.Equal(17, OrbitalStrike.Fans);
        var center = new WorldPosition(121, 96, 310);
        var points = new List<WorldPosition>();
        for (var i = 0; i < OrbitalStrike.Fans; ++i)
        {
            var (ms, p) = OrbitalStrike.ReturnAt(center, i);
            Assert.Equal(4650 + 200 * i, ms);
            Assert.InRange(p.DistanceTo(center), 32, 67);
            Assert.True(points.All(x => x.DistanceTo(p) > 4));
            points.Add(p);
        }
    }

    [KilnTest]
    public void Pulse_accelerates_down_the_fixed_beam_and_stops_at_the_surface()
    {
        var target = new WorldPosition(25, 300, 17);
        var top = target with { Y = target.Y + OrbitalStrike.Height };
        Assert.True(OrbitalStrike.BeamMs > 0 && OrbitalStrike.BeamMs < OrbitalStrike.PulseMs);
        Assert.True(OrbitalStrike.PulseMs < OrbitalStrike.ImpactMs);
        Assert.True(OrbitalStrike.PulseAt(target, 0) == top && OrbitalStrike.PulseAt(target, OrbitalStrike.PulseMs) == top);
        var last = top;
        double step = 0;
        for (int i = 1; i <= 10; ++i)
        {
            var point = OrbitalStrike.PulseAt(target,
                OrbitalStrike.PulseMs + (OrbitalStrike.ImpactMs - OrbitalStrike.PulseMs) * i / 10);
            Assert.True(point.X == target.X && point.Z == target.Z && point.Y >= target.Y);
            Assert.True(last.Y - point.Y > step);
            step = last.Y - point.Y;
            last = point;
        }
        Assert.True(last == target && OrbitalStrike.PulseAt(target, OrbitalStrike.ImpactMs + 1200) == target);
    }

    [KilnTest]
    public void Orbital_Strike_has_a_single_item_no_recipe_and_both_impact_stages()
    {
        var spell = Assert.NotNull(Blocks.Find("orbital-strike", "more-spells") as SpellHandle);
        Assert.True(spell.Eternal == null && spell.Block.Recipe == null);
        Assert.True(spell.Block.Level == 55 && spell.Block.MaxCharges == 1 && spell.Block.Like == EternalSpell.DefaultStarter);
        Assert.True(spell.Block.Cast.AimRange == OrbitalStrike.Reach && spell.Block.Cast.AimRadius == OrbitalCrater.Radius);
        var item = Assert.NotNull(Content.ItemData.Get("more-spells.orbital-strike"));
        Assert.Equal(1.0, item.Get("maxStackSize").Number);
        Assert.True((item.Get("flags").Name ?? "").Contains("HasPIDE"), "one persistent item like the native Eternal");
        Assert.True(Content.Recipes.Get("more-spells.orbital-strike.recipe") == null);
        Assert.True(Content.Recipes.Get("more-spells.orbital-strike-eternal.recipe") == null);
        foreach (var suffix in new[] { "target", "gate", "column", "current", "scorch", "pulse", "wake", "detonation", "aftershock", "crown" })
            Assert.NotNull(Blocks.Find("orbital-" + suffix, "more-spells"), suffix);
        foreach (var (name, radius) in new[] { ("orbital-ignition", OrbitalCrater.SearRadius), ("orbital-blast", OrbitalStrike.BlastRadius) })
        {
            var stage = Assert.NotNull(Blocks.Find(name, "more-spells") as BlockHandle<AbilityBlock>);
            var zone = Assert.NotNull(stage.Block.Delivery as ZoneBlock);
            Assert.True(zone.Radius == radius && zone.Ahead == 0 && zone.Affects == AreaAffects.Enemies);
            Assert.True(zone.Seconds > 0 && zone.TickEvery > zone.Seconds);
        }
    }
}
