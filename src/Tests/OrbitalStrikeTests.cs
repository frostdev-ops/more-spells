// SPDX-License-Identifier: MIT
using Kiln;
using Kiln.Testing;
using Assert = Kiln.Testing.Assert;

namespace MoreSpells;

public sealed class OrbitalStrikeTests
{
    [KilnTest]
    public void A_search_for_the_target_is_over_with_its_caster_and_its_world()
    {
        EntityId caster = new(11), other = new(12);
        var search = new OrbitalStrike.Search();
        var first = search.Begin(caster);
        search.Left(other);
        Assert.True(search.Busy && search.Runs(first), "somebody else left");
        search.Left(caster);
        Assert.False(search.Busy || search.Runs(first), "its caster left: the sky is free, and it strikes nowhere");
        var second = search.Begin(other);
        search.End(first);   // the first one's wait is over only now
        Assert.True(search.Runs(second), "the next one's search goes on");
        search.Clear();
        Assert.False(search.Busy || search.Runs(second), "the world stopped");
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

        // On a slope the target's own surface reaches a little into the column.
        var slope = Enumerable.Repeat(Voxel.Of(19, 0), 219).ToArray();
        slope[0] = Voxel.Of(2, 4);
        Assert.True(OrbitalStrike.SkyRefusal(normal, slope) == null, "a sliver of the slope");
        slope[0] = Voxel.Of(2, 200);
        Assert.True(OrbitalStrike.SkyRefusal(normal, slope) != null, "rock");
        slope[0] = Voxel.Of(128, 0);
        Assert.True(OrbitalStrike.SkyRefusal(normal, slope) != null, "a building");
        (slope[0], slope[4]) = (Voxel.Of(19, 0), Voxel.Of(2, 4));
        Assert.True(OrbitalStrike.SkyRefusal(normal, slope) != null, "in the open sky a sliver counts");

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
        Assert.Equal(2500, OrbitalStrike.BeamMs);
        Assert.Equal(3850, OrbitalStrike.HushMs);
        Assert.Equal(4250, OrbitalStrike.PulseMs);
        Assert.Equal(5800, OrbitalStrike.ImpactMs);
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
        // no ground ring: the game's ring stops 31 m out, and Kiln's aim follows it for a spell that shows it
        Assert.True(spell.Block.Cast is { Aim: null or CastAim.View, AimRange: null, AimRadius: null });
        var item = Assert.NotNull(Content.ItemData.Get("more-spells.orbital-strike"));
        Assert.Equal(1.0, item.Get("maxStackSize").Number);
        Assert.True((item.Get("flags").Name ?? "").Contains("HasPIDE"), "one persistent item like the native Eternal");
        Assert.True(Content.Recipes.Get("more-spells.orbital-strike.recipe") == null);
        Assert.True(Content.Recipes.Get("more-spells.orbital-strike-eternal.recipe") == null);
        foreach (var suffix in new[] { "target", "gate", "column", "scorch", "pulse", "wake", "ejecta", "rockfall" }.Concat(OrbitalStrike.Blast.Select(b => b.Name)))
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
