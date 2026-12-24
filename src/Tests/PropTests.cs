// SPDX-License-Identifier: MIT
// What the areas of the spells do to things (src/Impacts/PropAreas.cs, PropBreaking.cs). The shapes, the times and the damage are plain numbers
// and run offline too; the rest read back the running game's data: that every area spell runs the code, that its program is known, and that the
// feelers have the size and the program they should. What a thing really loses, a server test shows (docs/PLAYTEST.md).
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Kiln;
using Kiln.Testing;
using Assert = Kiln.Testing.Assert;

namespace MoreSpells;

public sealed class PropTests
{
    private const string Mod = "more-spells";
    private static readonly WorldPosition Here = new(1000, 200, -500);
    private static WorldPosition Off(double x, double y, double z) => new(Here.X + x, Here.Y + y, Here.Z + z);
    private static EffectRef Hit(int wood, int stone, int metal) => new EffectBlock { Damage = new DamageBlock { Fire = 10, Flat = true, Wood = wood, Stone = stone, Metal = metal } };

    [KilnTest]
    public void A_ball_and_a_ring_reach_what_stands_in_them()
    {
        var ball = new PropArea { Spell = "x", Radius = 5, Each = new(1, 1, 1) };
        Assert.True(ball.Reaches(Here, Vector3.UnitZ, Off(5.5, 0, 0)), "a thing is wider than its origin");
        Assert.True(!ball.Reaches(Here, Vector3.UnitZ, Off(6, 0, 0)), "and not that wide");
        Assert.True(ball.Reaches(Here, Vector3.UnitZ, Off(0, -6.5, 0)), "its top is in it");
        Assert.True(!ball.Reaches(Here, Vector3.UnitZ, Off(0, 6.5, 0)), "a floor above");
        var ring = new PropArea { Spell = "x", Shape = PropShape.Ring, Radius = 4, Inner = 2, Each = new(1, 1, 1) };
        Assert.True(!ring.Reaches(Here, Vector3.UnitZ, Off(0.5, 0, 0.5)), "the middle of a ring is free");
        Assert.True(ring.Reaches(Here, Vector3.UnitZ, Off(0, 0, 3)), "the ring");
    }

    [KilnTest]
    public void A_cone_reaches_ahead_and_never_behind()
    {
        var cone = new PropArea { Spell = "x", Shape = PropShape.Cone, Radius = 12, Angle = 70, Each = new(1, 1, 1) };
        var way = Vector3.UnitX;
        Assert.True(cone.Reaches(Here, way, Off(11, -1, 0)), "ahead");
        Assert.True(cone.Reaches(Here, way, Off(8, -1, 5)), "inside its edge");
        Assert.True(!cone.Reaches(Here, way, Off(5, -1, 7)), "beside it");
        Assert.True(!cone.Reaches(Here, way, Off(-2, -1, 0)), "behind");
        Assert.True(!cone.Reaches(Here, way, Off(13.5, -1, 0)), "too far");
        // the ball its feeler fills holds all of it
        var middle = cone.Middle(Here, way);
        var half = 35 * Math.PI / 180;
        foreach (var corner in new[] { Here, Off(12, 0, 0), Off(12 * Math.Cos(half), 0, 12 * Math.Sin(half)), Off(12 * Math.Cos(half), 12 * Math.Sin(half), 0) })
            Assert.True(middle.DistanceTo(corner) <= cone.Around, $"{corner} is outside the feeler of {cone.Around} at {middle}");
    }

    [KilnTest]
    public void A_wall_stands_across_the_way_its_caster_looks()
    {
        var wall = new PropArea { Spell = "x", Shape = PropShape.Wall, Length = 15, Width = 2, Each = new(1, 1, 1) };
        foreach (var turn in new[] { 0f, 0.7f, 2.4f })
        {
            var way = Vector3.Transform(Vector3.UnitZ, Quaternion.CreateFromAxisAngle(Vector3.UnitY, turn));
            var side = Vector3.Transform(Vector3.UnitX, Quaternion.CreateFromAxisAngle(Vector3.UnitY, turn));
            WorldPosition At(float along, float through, double up = 0) => Off(side.X * along + way.X * through, up, side.Z * along + way.Z * through);
            Assert.True(wall.Reaches(Here, way, At(7.5f, 0)) && wall.Reaches(Here, way, At(-7.5f, 0)), "both ends");
            Assert.True(wall.Reaches(Here, way, At(0, 1.5f)) && !wall.Reaches(Here, way, At(0, 3)), "as thick as it is");
            Assert.True(!wall.Reaches(Here, way, At(9, 0)), "past its end");
            Assert.True(wall.Reaches(Here, way, At(7, 0, 4)) && !wall.Reaches(Here, way, At(0, 0, 4)), "up a slope at its end, not a floor above its middle");
        }
    }

    [KilnTest]
    public void An_area_hits_things_as_often_as_creatures_and_an_Eternal_harder()
    {
        var zone = new ZoneBlock { Radius = 5, Seconds = 4, TickEvery = 0.5, OnStart = [Hit(4, 14, 4)], Effects = [Hit(2, 4, 2)] };
        var plain = Assert.NotNull(PropArea.Of("x", zone, null));
        Assert.Equal(8, plain.Hits, "Kiln's zone hits at 0, 0.5, ... 3.5 s");
        Assert.Equal(new PropDamage(6, 18, 6), plain.At(0), "the opening blow and the first tick come together");
        Assert.Equal(new PropDamage(2, 4, 2), plain.At(1), "then the ticks");
        var kinds = Assert.NotNull(PropArea.Of("x", zone, new EternalSpell { Damage = new DamageBlock { Ice = 9, Wood = 5, Stone = 17, Metal = 5 } }));
        Assert.Equal((new PropDamage(5, 17, 5), new PropDamage(2, 4, 2)), (kinds.First, kinds.Each), "an Eternal's own kinds are its main hit's");
        var more = Assert.NotNull(PropArea.Of("x", zone, new EternalSpell { Damage = EternalDamage.Times(1.5) }));
        Assert.Equal((new PropDamage(6, 21, 6), new PropDamage(3, 6, 3)), (more.First, more.Each), "a factor counts for all of them");
        Assert.True(PropArea.Of("x", zone with { OnStart = null, Effects = [Hit(0, 0, 0)] }, null) == null, "nothing to do to things");
        var bolt = new ProjectileBlock { Speed = 30, OnImpact = [new EffectBlock { Area = new AreaBlock { Radius = 3, Effects = [Hit(2, 8, 2)] } }] };
        Assert.Equal((3f, new PropDamage(2, 8, 2), 1), (PropArea.Of("x", bolt, null)!.Radius, PropArea.Of("x", bolt, null)!.Each, PropArea.Of("x", bolt, null)!.Hits), "a bolt's burst");
    }

    [KilnTest]
    public void A_walking_area_looks_again_before_it_is_out_of_what_it_felt()
    {
        foreach (var (radius, walks) in new[] { (6f, true), (1.6f, true), (2.4f, true), (3f, false), (18f, false), (35f, false) })
        {
            var area = new PropArea { Spell = "x", Radius = radius, Walks = walks, Each = new(1, 1, 1) };
            Assert.True(area.Feeler >= area.Around, $"{radius} m: its feeler ({area.Feeler}) holds it");
            if (walks) Assert.True(area.Feeler - area.Around >= 2 && area.Room < area.Feeler - area.Around, $"{radius} m: room to walk");
        }
    }

    /// <summary>Every spell whose area has wood, stone or metal damage runs the code with it, plain and Eternal, and no other does.</summary>
    [KilnTest]
    public void Every_area_spell_hits_things_and_its_program_is_known()
    {
        var programs = PropBreaking.Programs().Values.ToHashSet();
        foreach (var spell in PropBreaking.Spells)
        {
            var handle = Assert.NotNull(Blocks.Find(spell, Mod) as SpellHandle, $"{spell}: a spell block");
            var plain = Assert.NotNull(PropBreaking.AreaOf(spell, false), $"{spell}: an area that hurts things");
            var eternal = Assert.NotNull(PropBreaking.AreaOf(spell, true), $"{spell}: its Eternal's");
            Assert.True(eternal.At(0).Wood + eternal.At(0).Stone + eternal.At(0).Metal >= plain.At(0).Wood + plain.At(0).Stone + plain.At(0).Metal, $"{spell}: an Eternal is no weaker");
            Assert.True(plain.Feeler >= plain.Around, $"{spell}: {plain.Around} m fit no feeler");
            Assert.True(programs.Contains((spell, false)), $"{spell}: its program");
            // the cast names the item, and so which of the two it was
            Assert.Equal((handle.Id, Assert.NotNull(handle.Eternal, $"{spell}: an Eternal").Id),
                (GreaterEvocation.ItemOf(spell).Value, GreaterEvocation.ItemOf(spell + "-eternal").Value), $"{spell}: the items' ids");
            var runs = handle.Block.Delivery is ProjectileBlock p ? p.OnImpact! : handle.Block.OnCast;
            var native = handle.Block.Delivery is ProjectileBlock ? "PropBurst" : "PropArea";
            Assert.True(runs != null && runs.Any(e => e.Inline?.Run?.ToString()?.EndsWith(native, StringComparison.Ordinal) == true), $"{spell}: runs {native}");
        }
    }

    /// <summary>Drain Life, Venom Darts, Cloudkill (0.3.7) and Stinking Cloud (0.3.8) leave things alone, as the running game has them: a copy keeps
    /// what its game spell did to things unless it says 0.</summary>
    [KilnTest]
    public void Four_spells_leave_things_alone()
    {
        foreach (var spell in new[] { "drain-life", "venom-darts", "cloudkill", "stinking-cloud" })
        {
            foreach (var name in new[] { spell, spell + "-eternal" })
            {
                var data = Assert.NotNull(Content.ItemData.Get($"{Mod}.{name}"), $"{name}: the item's data");
                foreach (var kind in new[] { "woodDamage", "stoneDamage", "metalDamage" })
                    Assert.Equal(0.0, data.Get("damageSetup.distribution." + kind).Number, $"{name}: {kind}");
            }
            if (spell != "drain-life") Assert.True(PropBreaking.AreaOf(spell, false) == null && PropBreaking.AreaOf(spell, true) == null, $"{spell}: no area that hurts things");
        }
    }

    /// <summary>What the areas leave alone and what not, on the game's own things. A name this build of the game does not have is passed over.</summary>
    [KilnTest]
    public void An_area_spares_crops_and_plants_and_breaks_furniture()
    {
        if (!Content.Available || !Content.Ready) { Assert.Skip("no content registry here"); return; }
        var seen = 0;
        foreach (var (name, breaks) in new[]
                 {
                     ("T1_Plant_Growth_Tomato_Seedling_1", false), ("T3_Plant_Growth_Flax_Seedling_2_harvest", false),
                     ("Scatter_Loot_Grassland_Above_Bush_04_c", false), ("Scatter_Loot_Wetland_Bush_Monstera_c", false),
                     ("Base_Furniture_Barrel", false),   // the game's own shield
                     ("Prop_Decoration_T1_Storage_24", true), ("Prop_Destructible_Furniture_Crate01_B_Wood", true),
                 })
        {
            if (Content.Templates.Get(name) is not { } template) continue;
            seen++;
            Assert.Equal(breaks, PropBreaking.Breaks(template), name);
        }
        // every stage of every crop, those of a later game too
        foreach (var crop in Content.Templates.Where(t => t.Name.Contains("_Plant_Growth_", StringComparison.Ordinal)))
        {
            seen++;
            Assert.True(!PropBreaking.Breaks(crop), $"{crop.Name}: a spell over a garden would destroy it");
        }
        if (seen == 0) Assert.Skip("none of these things is in this build of the game");
    }

    [KilnTest]
    public void The_feelers_are_explosions_without_a_look_a_sound_or_a_blow()
    {
        var hashes = new HashSet<string>();
        foreach (var size in PropArea.Feelers)
        {
            var feeler = Assert.NotNull(Content.Templates.Get($"{Mod}.feeler-{size}"), $"the feeler of {size} m");
            Assert.Equal(PropBreaking.FeelProgram, feeler.Get("Impact.program").Guid, $"{size} m: its program");
            Assert.Equal((double)size, feeler.GetNumber("ColliderResourceComponent.colliders[0].dataArray[0].shape.radius"), $"{size} m: its size");
            Assert.True(hashes.Add(feeler.GetJson("ColliderResourceComponent.colliders[0].joltObjects[0].hash")!.ToString()), $"{size} m: a body of its own");
            Assert.Equal(Guid.Empty, feeler.Get("VfxComponentResource.vfx").Guid, "nothing to see");
            Assert.Equal(Guid.Empty, feeler.Get("OnDestroy.sfx").Guid, "nothing to hear");
        }
    }
}
