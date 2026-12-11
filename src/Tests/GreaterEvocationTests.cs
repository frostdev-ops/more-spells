// SPDX-License-Identifier: MIT
// Lab tests of the Greater Evocation spells: `kiln test more-spells`. They read back what blocks/greater-evocation.json became in the running
// game's data, for each of the eight spells and its Eternal: the item, its level and mana, its power and damage kind, the recipe at the
// Alchemist, the delivery's parts (the volley's count, the zone at the aim point, the sphere that moves, the line of fire), and the Eternal being
// one Legendary item with four stat perks and its signature perk last. Three run the C# directly: the signature attributes' GUIDs (the
// perks name them), Call Lightning's one strike a tick, and the ring the meteors fall on. They cannot see a dart, a bolt or a meteor.
using System;
using System.Linq;
using Kiln;
using Kiln.Testing;
using Assert = Kiln.Testing.Assert;

namespace MoreSpells;

public sealed class GreaterEvocationTests
{
    private const string Mod = "more-spells";
    private const long Alchemist = 0xc86873f9L;
    private static string G(string name) => $"{Mod}.{name}";

    // The game's stat perks the Eternals take, by GUID (the local catalog's).
    private static readonly Guid ManaCost5 = Guid.Parse("2434a4d7-14da-405c-a3e6-791851936acc");
    private static readonly Guid MagicCrit5 = Guid.Parse("77cfe923-05e0-43c0-b76e-a615ee9853ba");
    private static readonly Guid Fire10 = Guid.Parse("53095b4b-f5c3-48f3-93cd-fb795a65c8c2");
    private static readonly Guid Fire5 = Guid.Parse("3fefd54b-e8cf-427c-bcb0-9a45cd45a347");
    private static readonly Guid Shroud10 = Guid.Parse("bb1f79e0-4422-4003-b718-ad5a8e312497");
    private static readonly Guid Shroud5 = Guid.Parse("05af1d13-cf7b-4bd3-a20b-d75ec9a17217");
    private static readonly Guid Lightning10 = Guid.Parse("7517b97b-3d93-46ff-9803-353625f5efc2");
    private static readonly Guid Lightning5 = Guid.Parse("428d0a5c-7a0d-4990-a786-941702d092a6");

    /// <param name="Name">The spell's block.</param>
    /// <param name="Level">The ammo spell's level.</param>
    /// <param name="Mana">Its mana cost.</param>
    /// <param name="Power">Its main hit's number (the tooltip's), or null when the spell has none (Meteor Swarm's hits are C#).</param>
    /// <param name="Kind">The game's damage field that holds the main hit.</param>
    /// <param name="EternalLevel">The Eternal's level.</param>
    /// <param name="EternalMana">Its mana cost.</param>
    /// <param name="EternalPower">Its main hit.</param>
    /// <param name="Perks">Its stat perks (the game's GUIDs) and, last, its signature perk's block.</param>
    /// <param name="Attribute">The GUID of the hidden attribute its signature perk grants.</param>
    /// <param name="Needs">What the ammo recipe takes.</param>
    /// <param name="EternalNeeds">What the Eternal's recipe takes besides the 20 ammo spells.</param>
    private sealed record Spell(string Name, int Level, int Mana, int? Power, string? Kind, int EternalLevel, int EternalMana, int? EternalPower,
        object[] Perks, string Attribute, (string Item, int Count)[] Needs, (string Item, int Count)[] EternalNeeds);

    private static readonly Spell[] Spells =
    [
        new("magic-missile", 7, 40, 11, "magicalFogDamage", 22, 52, 16,
            [Shroud10, ManaCost5, MagicCrit5, Shroud5, "magic-missile-extra-dart"], "ba17ae79-81df-599f-b44a-4bdc55ac8dcc",
            [("Material_T1_MushroomDrop_ShroudLiquid", 2), ("Material_T1_Resin", 2), ("Material_T1_Bonemeal", 1)],
            [("Material_T4_Lapislazuli", 3), ("Material_T4_Nitrate", 3), ("Material_T4_FellMist", 1)]),
        new("eldritch-blast", 13, 70, 44, "magicalFogDamage", 28, 90, 66,
            [Shroud10, ManaCost5, MagicCrit5, Shroud5, "eldritch-blast-twin-bolt"], "3668706a-61a7-5680-b152-f74eb179e4af",
            [("Material_T2_Amber", 2), ("Material_T2_Glow_Dust", 2), ("Material_T2_CorruptedBoarTusk", 2)],
            [("Material_T4_Lapislazuli", 4), ("Material_T4_FellMist", 2), ("Material_T5_Amethyst", 1)]),
        new("scorching-ray", 16, 85, 26, "magicalFireDamage", 31, 110, 39,
            [Fire10, ManaCost5, MagicCrit5, Fire5, "scorching-ray-extra-rays"], "94e4c8ed-45a0-5309-b77a-dcfc161afa14",
            [("Material_T3_Bronze_Bar", 2), ("Material_T3_Fossilized_Bone_Dust", 1), ("Material_T3_Ammoniak_Gland", 1)],
            [("Material_T5_Amethyst", 2), ("Material_T5_Obsidian", 2), ("Material_T4_Sulfur", 4)]),
        new("moonbeam", 16, 95, 20, "magicalFireDamage", 31, 120, 30,
            [Fire10, ManaCost5, MagicCrit5, Fire5, "moonbeam-dazzling-moonlight"], "08e64850-81b4-568a-b6ef-a7df0df121d4",
            [("Material_T3_Bronze_Bar", 1), ("Material_T3_Fossilized_Bone_Dust", 3), ("Material_T3_Ammoniak_Gland", 1)],
            [("Material_T5_Amethyst", 2), ("Material_T5_ChitinPowder", 2), ("Material_T4_FellMist", 2)]),
        new("flaming-sphere", 17, 100, 10, "magicalFireDamage", 32, 130, 15,
            [Fire10, ManaCost5, MagicCrit5, Fire5, "flaming-sphere-clinging-flame"], "9bf638c9-df5b-50e9-b92a-f70a9642538c",
            [("Material_T3_Bronze_Bar", 1), ("Material_T3_Fossilized_Bone_Dust", 1), ("Material_T3_Ammoniak_Gland", 3)],
            [("Material_T5_Amethyst", 2), ("Material_T5_Obsidian", 2), ("Material_T4_Sulfur", 5)]),
        new("call-lightning", 29, 160, 60, "magicalLightningDamage", 44, 205, 90,
            [Lightning10, ManaCost5, MagicCrit5, Lightning5, "call-lightning-forked-strike"], "9548cd5a-39c1-5762-bc1d-c4add9896e82",
            [("Material_T5_Amethyst", 2), ("Material_T5_Obsidian", 1), ("Material_T5_ChitinPowder", 1), ("Material_T3_ShroudAdhesive", 1)],
            [("Material_T6_Aquamarine_Dust", 4), ("Material_T6_Gold_Bar", 2), ("Material_T6_Fog_Essence03_ShroudRelic", 2)]),
        new("wall-of-fire", 30, 150, 18, "magicalFireDamage", 45, 195, 27,
            [Fire10, ManaCost5, MagicCrit5, Fire5, "wall-of-fire-roaring-wall"], "c7e78ffd-9b24-50c5-8bc8-e26c885eddc9",
            [("Material_T5_Amethyst", 1), ("Material_T5_Obsidian", 2), ("Material_T5_ChitinPowder", 2), ("Material_T3_ShroudAdhesive", 1)],
            [("Material_T6_Gold_Bar", 2), ("Material_T6_Green_Vitriol_Dust", 4), ("Material_T6_Aquamarine_Dust", 3)]),
        new("meteor-swarm", 46, 300, null, null, 50, 390, null,
            [Fire10, ManaCost5, MagicCrit5, Fire5, "meteor-swarm-fifth-meteor"], "3b459d6b-409c-5e8c-ac75-6cbedefc5f7d",
            [("Material_T7_Moonstone", 2), ("Material_T7_Diamond_Dust", 2), ("Material_T7_LavaPlant_Magma_Gel", 3), ("Material_T7_Celesthium_Bar", 1)],
            [("Material_T7_LavaPlant_Magma_Gel", 10), ("Material_T7_Celesthium_Bar", 2), ("Material_T7_Sparkling_Dust", 3)]),
    ];

    private static readonly string[] StatusBlocks = ["moonbeam-dazzle", "flaming-sphere-scorch", "wall-of-fire-inferno"];

    private static SpellHandle Handle(string name) =>
        Assert.NotNull(Blocks.Find(name, Mod) as SpellHandle, $"the spell block {name}");

    [KilnTest]
    public void The_greater_evocation_blocks_loaded_with_no_errors()
    {
        var report = Blocks.Report().GetValueOrDefault(Mod);
        Assert.True(report.Errors is { Count: 0 }, $"block errors: [{string.Join(" | ", report.Errors ?? [])}]");
        foreach (var spell in Spells)
        {
            Assert.NotNull(Handle(spell.Name).Eternal, $"{spell.Name}: its Eternal twin");
            Assert.NotNull(Blocks.Find((string)spell.Perks[4], Mod), $"{spell.Name}: its signature perk block");
        }
        foreach (var name in StatusBlocks) Assert.NotNull(Blocks.Find(name, Mod), $"status block {name}");
    }

    [KilnTest]
    public void Every_spell_and_its_Eternal_is_an_item_at_the_level_and_mana_of_its_design()
    {
        foreach (var spell in Spells)
        {
            foreach (var (name, level, mana) in new[] { (spell.Name, spell.Level, spell.Mana), (spell.Name + "-eternal", spell.EternalLevel, spell.EternalMana) })
            {
                Assert.NotNull(Content.Items.Get(G(name)), $"{name}: the item");
                var data = Assert.NotNull(Content.ItemData.Get(G(name)), $"{name}: the item's data");
                Assert.Equal((double)level, data.Get("itemLevelRange.minLevel").Number, $"{name}: level");
                Assert.Equal((double)level, data.Get("itemLevelRange.maxLevel").Number, $"{name}: one level");
                // the tooltip's first row is the mana cost (Kiln.Blocks puts it first, then the charge time)
                Assert.Equal((double)mana, data.Get("uiValues[0].value").Number, $"{name}: mana");
            }
        }
    }

    [KilnTest]
    public void Every_main_hit_is_its_power_in_the_kind_of_damage_of_its_design()
    {
        foreach (var spell in Spells.Where(s => s.Power != null))
        {
            foreach (var (name, level, power) in new[] { (spell.Name, spell.Level, spell.Power!.Value), (spell.Name + "-eternal", spell.EternalLevel, spell.EternalPower!.Value) })
            {
                var data = Assert.NotNull(Content.ItemData.Get(G(name)), $"{name}: the item's data");
                // the game's damage formula, as Kiln solves it (docs/kiln/modding/item-blocks.md, "What is derived")
                var made = (int)((float)(int)(10 * 0.15f * level + 10) * (float)data.Get("damageSetup.dmgMod").Number * (float)data.Get("damageSetup.speedMod").Number);
                Assert.InRange(made, power - 1, power + 1, $"{name}: power");
                Assert.InRange(data.Get("damageSetup.distribution." + spell.Kind).Number, 0.999, 1.001, $"{name}: {spell.Kind}");
            }
        }
    }

    [KilnTest]
    public void Every_spell_is_crafted_at_the_Alchemist_and_every_Eternal_takes_twenty_of_its_ammo_spell()
    {
        foreach (var spell in Spells)
        {
            var recipe = Assert.NotNull(Content.Recipes.Get(G(spell.Name) + ".recipe"), $"{spell.Name}: the recipe");
            Assert.Equal(Alchemist, recipe.Get("workshopId").Integer, $"{spell.Name}: the Alchemist");
            Assert.Equal(spell.Needs.Length, recipe.Inputs.Count, $"{spell.Name}: how many ingredients");
            foreach (var (item, count) in spell.Needs)
                Assert.True(recipe.Inputs.Contains(RecipeStack.Of(item, count)), $"{spell.Name}: {count} of {item}");
            Assert.Equal(1, recipe.Outputs.Count, $"{spell.Name}: one output");
            Assert.Equal(RecipeStack.Of(G(spell.Name), 20), recipe.Outputs[0], $"{spell.Name}: twenty charges");

            var eternal = spell.Name + "-eternal";
            var made = Assert.NotNull(Content.Recipes.Get(G(eternal) + ".recipe"), $"{eternal}: the recipe");
            Assert.Equal(Alchemist, made.Get("workshopId").Integer, $"{eternal}: the Alchemist");
            Assert.Equal(spell.EternalNeeds.Length + 1, made.Inputs.Count, $"{eternal}: how many ingredients");
            Assert.True(made.Inputs.Contains(RecipeStack.Of(G(spell.Name), 20)), $"{eternal}: 20 of {spell.Name}");
            foreach (var (item, count) in spell.EternalNeeds)
                Assert.True(made.Inputs.Contains(RecipeStack.Of(item, count)), $"{eternal}: {count} of {item}");
            Assert.Equal(1, made.Outputs.Count, $"{eternal}: one output");
            Assert.Equal(RecipeStack.Of(G(eternal), 1), made.Outputs[0], $"{eternal}: one item");
        }
    }

    [KilnTest]
    public void Every_Eternal_is_one_Legendary_item_with_four_stat_perks_and_its_signature_perk_last()
    {
        foreach (var spell in Spells)
        {
            var ammo = Assert.NotNull(Content.ItemData.Get(G(spell.Name)), $"{spell.Name}: the item's data");
            Assert.True(ammo.Get("maxStackSize").Number > 1, $"{spell.Name}: an ammo spell stacks");
            var name = spell.Name + "-eternal";
            var data = Assert.NotNull(Content.ItemData.Get(G(name)), $"{name}: the item's data");
            Assert.Equal(1.0, data.Get("maxStackSize").Number, $"{name}: one per stack");
            Assert.Equal("Legendary", data.Get("rarity").Name, $"{name}: rarity");
            Assert.True((data.Get("flags").Name ?? "").Contains("HasPIDE"), $"{name}: an item entity of its own, as the game's Eternals ({data.Get("flags").Name})");
            Assert.Equal(5, spell.Perks.Length, $"{name}: five enhancements");
            for (var i = 0; i < 5; i++)
            {
                var want = spell.Perks[i] is Guid g ? g : Assert.NotNull(Blocks.Find((string)spell.Perks[i], Mod), $"{name}: perk block {spell.Perks[i]}").Guid;
                Assert.Equal(want, data.Get($"perkReferences[{i}]").Guid, $"{name}: perk {i}");
            }
        }
    }

    // ------------------------------------------------------------------------------------------------ the delivery's parts -----

    [KilnTest]
    public void The_darts_bolts_and_rays_fly_as_the_design_says()
    {
        var missile = Assert.NotNull(Handle("magic-missile").Block.Delivery as ProjectileBlock, "Magic Missile flies as a projectile");
        Assert.Equal(3, missile.Count, "Magic Missile: three darts");
        Assert.NotNull(missile.Homing, "Magic Missile: they curve toward the target");
        var blast = Assert.NotNull(Handle("eldritch-blast").Block.Delivery as ProjectileBlock, "Eldritch Blast flies as a projectile");
        Assert.Equal(1, blast.Count, "Eldritch Blast: one bolt");
        var ray = Assert.NotNull(Handle("scorching-ray").Block.Delivery as ProjectileBlock, "Scorching Ray flies as a projectile");
        Assert.Equal(3, ray.Count, "Scorching Ray: three rays");
        Assert.True(ray.Spread > 0, "Scorching Ray: they fan out");
    }

    [KilnTest]
    public void Moonbeam_and_Call_Lightning_fall_where_the_caster_aims()
    {
        var moon = Assert.NotNull(Handle("moonbeam").Block.Delivery as ZoneBlock, "Moonbeam is a zone");
        Assert.Equal(PlaceAt.Aim, moon.At, "Moonbeam: at the aim point");
        Assert.Equal(10.0, moon.Seconds, "Moonbeam: ten seconds");
        var storm = Assert.NotNull(Handle("call-lightning").Block.Delivery as ZoneBlock, "Call Lightning is a zone");
        Assert.Equal(PlaceAt.Aim, storm.At, "Call Lightning: at the aim point");
        Assert.Equal(20.0, storm.Seconds, "Call Lightning: twenty seconds");
        Assert.Equal(2.0, storm.TickEvery, "Call Lightning: a strike every two seconds");
    }

    [KilnTest]
    public void The_sphere_moves_and_the_wall_is_a_line()
    {
        var sphere = Assert.NotNull(Handle("flaming-sphere").Block.Delivery as ZoneBlock, "Flaming Sphere is a zone");
        Assert.Equal(15.0, sphere.Seconds, "Flaming Sphere: fifteen seconds");
        Assert.Equal(PlaceAt.Aim, sphere.At, "Flaming Sphere: starts at the aim point");
        Assert.Equal(ZoneToward.NearestEnemy, Assert.NotNull(sphere.Moves, "Flaming Sphere moves").Toward, "Flaming Sphere: toward the nearest foe");
        var wall = Assert.NotNull(Handle("wall-of-fire").Block.Delivery as ZoneBlock, "Wall of Fire is a zone");
        Assert.Equal(AreaShape.Line, wall.Shape, "Wall of Fire: a line");
        Assert.Equal(15.0, wall.Length, "Wall of Fire: fifteen metres");
        Assert.Equal(15.0, wall.Seconds, "Wall of Fire: fifteen seconds");
    }

    [KilnTest]
    public void Meteor_Swarm_is_cast_on_the_caster_and_its_meteors_are_the_natives()
    {
        Assert.NotNull(Handle("meteor-swarm").Block.Delivery as SelfBlock, "Meteor Swarm: a cast on the caster, whose effect is the native");
        Assert.True(GreaterEvocation.EternalMeteors == GreaterEvocation.Meteors + 1, "the Eternal's signature adds one meteor");
        Assert.True(GreaterEvocation.EternalMeteorDamage > GreaterEvocation.MeteorDamage, "the Eternal's meteors hit harder");
    }

    // ------------------------------------------------------------------------------------------------------ the C# -----

    /// <summary>The signature perks name their hidden attribute by GUID; the attribute the mod defines must have that GUID.</summary>
    [KilnTest]
    public void Every_signature_perk_names_the_GUID_of_the_attribute_the_code_reads()
    {
        foreach (var spell in Spells)
        {
            var attribute = Assert.NotNull(Attributes.FindMod($"{Mod}:{spell.Name}-signature"),
                $"{spell.Name}: the signature attribute (GreaterEvocation.Register(this) in OnLoad)");
            Assert.Equal(Guid.Parse(spell.Attribute), attribute.Guid, $"{spell.Name}: the attribute's GUID the perk grants");
            Assert.True(!attribute.Shown, $"{spell.Name}: the attribute is hidden");
        }
    }

    /// <summary>Call Lightning's zone reaches every foe each tick: only the first takes the bolt, a second takes the fork, nobody twice, and the
    /// next tick starts afresh.</summary>
    [KilnTest]
    public void Call_Lightning_strikes_one_foe_a_tick_and_forks_to_one_more()
    {
        const uint zone = 0xca11_0001u;
        var a = new EntityId(0x7fff_fe01u);
        var b = new EntityId(0x7fff_fe02u);
        var c = new EntityId(0x7fff_fe03u);
        Assert.True(!GreaterEvocation.TakeStrike(zone, b, 1_000, fork: true), "no fork before a strike");
        Assert.True(GreaterEvocation.TakeStrike(zone, a, 1_000, fork: false), "the first foe takes the bolt");
        Assert.True(!GreaterEvocation.TakeStrike(zone, b, 1_000, fork: false), "the second does not");
        Assert.True(!GreaterEvocation.TakeStrike(zone, a, 1_000, fork: true), "the fork never goes to the foe already struck");
        Assert.True(GreaterEvocation.TakeStrike(zone, b, 1_000, fork: true), "the fork goes to the second foe");
        Assert.True(!GreaterEvocation.TakeStrike(zone, c, 1_000, fork: true), "one fork a tick");
        Assert.True(!GreaterEvocation.TakeStrike(zone, c, 2_000, fork: false), "a second later is still the same tick");
        Assert.True(GreaterEvocation.TakeStrike(zone, c, 3_000, fork: false), "a tick two seconds on strikes again");
        Assert.True(GreaterEvocation.TakeStrike(zone + 1, a, 3_000, fork: false), "another storm counts for itself");
    }

    /// <summary>The meteors fall on a ring of the same radius around the aim point, each at its own spot.</summary>
    [KilnTest]
    public void The_meteors_fall_on_a_ring_around_the_aim_point()
    {
        foreach (var count in new[] { GreaterEvocation.Meteors, GreaterEvocation.EternalMeteors })
        {
            var spots = Enumerable.Range(0, count).Select(i => GreaterEvocation.RingSpot(i, count, 0.7)).ToList();
            foreach (var (x, z) in spots)
                Assert.InRange(Math.Sqrt(x * x + z * z), GreaterEvocation.MeteorRing - 0.001, GreaterEvocation.MeteorRing + 0.001, "on the ring");
            Assert.Equal(count, spots.Distinct().Count(), $"{count} meteors, {count} spots");
        }
    }
}
