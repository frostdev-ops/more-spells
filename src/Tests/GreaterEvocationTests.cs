// SPDX-License-Identifier: MIT
// Lab tests of the Greater Evocation spells: `kiln test more-spells`. They read back what blocks/greater-evocation.json became in the running
// game's data, for each of the twelve spells and its Eternal: the item, its level and mana, its power and damage kind, the recipe at the
// Alchemist, the delivery's parts (the volley's count, the zone at the aim point, the sphere that moves, the line of fire), and the Eternal being
// one Legendary item with four stat perks and its signature perk last. The rest run the C# directly: the item ids it derives, the Eternals'
// volleys against the ammo blocks, the signature attributes' GUIDs (the perks name them), Call Lightning's strike and fork a tick, the
// meteors' spots and the Burning they apply. They cannot see a dart, a bolt or a meteor.
using System;
using System.Linq;
using System.Numerics;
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
    /// <param name="Perks">Its stat perks (the game's GUIDs, or the game's perk names "Perk_...") and, last, its signature perk's block.</param>
    /// <param name="Attribute">The GUID of the hidden attribute its signature perk grants; null for the four darts (0.3.0), whose signatures
    /// are plain onHit and onKill perks with no code.</param>
    /// <param name="Needs">What the ammo recipe takes.</param>
    /// <param name="EternalNeeds">What the Eternal's recipe takes besides the 20 ammo spells.</param>
    private sealed record Spell(string Name, int Level, int Mana, int? Power, string? Kind, int EternalLevel, int EternalMana, int? EternalPower,
        object[] Perks, string? Attribute, (string Item, int Count)[] Needs, (string Item, int Count)[] EternalNeeds);

    private static readonly Spell[] Spells =
    [
        new("magic-missile", 7, 12, 11, "magicalFogDamage", 22, 26, 16,
            [Shroud10, ManaCost5, MagicCrit5, Shroud5, "magic-missile-extra-dart"], "ba17ae79-81df-599f-b44a-4bdc55ac8dcc",
            [("Material_T1_MushroomDrop_ShroudLiquid", 2), ("Material_T1_Resin", 2), ("Material_T1_Bonemeal", 1)],
            [("Material_T4_Lapislazuli", 3), ("Material_T4_Nitrate", 3), ("Material_T4_FellMist", 1)]),
        // 0.3.0: Magic Missile's four elements (docs/BALANCE.md "0.3.0 new spells")
        new("frost-darts", 12, 15, 12, "magicalIceDamage", 24, 30, 17,
            ["Perk_DamageMod_Ice_All_Magical_10", ManaCost5, MagicCrit5, "Perk_DamageMod_Ice_All_Magical_5", "frost-darts-frostbite"], null,
            [("Material_T2_Glow_Dust", 2), ("Material_T1_Salt", 2), ("Material_T2_Amber", 1)],
            [("Material_T4_Lapislazuli", 3), ("Material_T4_Nitrate", 2), ("Material_T4_FellMist", 1)]),
        new("fire-darts", 13, 15, 12, "magicalFireDamage", 25, 30, 17,
            [Fire10, ManaCost5, MagicCrit5, Fire5, "fire-darts-flare"], null,
            [("Material_T2_Amber", 2), ("Material_T1_Tar", 2), ("Material_T2_Glow_Dust", 1)],
            [("Material_T4_Sulfur", 3), ("Material_T4_Lapislazuli", 2), ("Material_T4_FellMist", 1)]),
        new("shocking-darts", 17, 17, 14, "magicalLightningDamage", 30, 34, 20,
            [Lightning10, ManaCost5, MagicCrit5, Lightning5, "shocking-darts-chain-spark"], null,
            [("Material_T3_Bronze_Bar", 2), ("Material_T3_Ammoniak_Gland", 1), ("Material_T3_Fossilized_Bone_Dust", 1)],
            [("Material_T5_Amethyst", 2), ("Material_T5_Obsidian", 1), ("Material_T4_Nitrate", 3)]),
        new("venom-darts", 19, 17, 9, "poisonDamage", 32, 34, 13,
            [ManaCost5, MagicCrit5, "Perk_Increase_Crit_Damage_T3", "Perk_Recharge_Mana_T3", "venom-darts-contagion"], null,
            [("Material_T3_CorrosiveBlood", 1), ("Material_T3_Fossilized_Bone_Dust", 2), ("Material_T3_Ammoniak_Gland", 1)],
            [("Material_T5_Amethyst", 2), ("Material_T5_ChitinPowder", 2), ("Material_T4_FellMist", 2)]),
        new("eldritch-blast", 13, 52, 48, "magicalFogDamage", 28, 115, 64,
            [Shroud10, ManaCost5, MagicCrit5, Shroud5, "eldritch-blast-twin-bolt"], "3668706a-61a7-5680-b152-f74eb179e4af",
            [("Material_T2_Amber", 2), ("Material_T2_Glow_Dust", 2), ("Material_T2_CorruptedBoarTusk", 2)],
            [("Material_T4_Lapislazuli", 4), ("Material_T4_FellMist", 2), ("Material_T5_Amethyst", 1)]),
        new("scorching-ray", 16, 80, 26, "magicalFireDamage", 31, 145, 32,
            [Fire10, ManaCost5, MagicCrit5, Fire5, "scorching-ray-extra-rays"], "94e4c8ed-45a0-5309-b77a-dcfc161afa14",
            [("Material_T3_Bronze_Bar", 2), ("Material_T3_Fossilized_Bone_Dust", 1), ("Material_T3_Ammoniak_Gland", 1)],
            [("Material_T5_Amethyst", 2), ("Material_T5_Obsidian", 2), ("Material_T4_Sulfur", 4)]),
        new("moonbeam", 16, 86, 20, "magicalFireDamage", 31, 138, 30,
            [Fire10, ManaCost5, MagicCrit5, Fire5, "moonbeam-dazzling-moonlight"], "08e64850-81b4-568a-b6ef-a7df0df121d4",
            [("Material_T3_Bronze_Bar", 1), ("Material_T3_Fossilized_Bone_Dust", 3), ("Material_T3_Ammoniak_Gland", 1)],
            [("Material_T5_Amethyst", 2), ("Material_T5_ChitinPowder", 2), ("Material_T4_FellMist", 2)]),
        new("flaming-sphere", 17, 96, 4, "magicalFireDamage", 32, 162, 6,
            [Fire10, ManaCost5, MagicCrit5, Fire5, "flaming-sphere-clinging-flame"], "9bf638c9-df5b-50e9-b92a-f70a9642538c",
            [("Material_T3_Bronze_Bar", 1), ("Material_T3_Fossilized_Bone_Dust", 1), ("Material_T3_Ammoniak_Gland", 3)],
            [("Material_T5_Amethyst", 2), ("Material_T5_Obsidian", 2), ("Material_T4_Sulfur", 5)]),
        new("call-lightning", 29, 175, 52, "magicalLightningDamage", 44, 245, 78,
            [Lightning10, ManaCost5, MagicCrit5, Lightning5, "call-lightning-forked-strike"], "9548cd5a-39c1-5762-bc1d-c4add9896e82",
            [("Material_T5_Amethyst", 2), ("Material_T5_Obsidian", 1), ("Material_T5_ChitinPowder", 1), ("Material_T3_ShroudAdhesive", 1)],
            [("Material_T6_Aquamarine_Dust", 4), ("Material_T6_Gold_Bar", 2), ("Material_T6_Fog_Essence03_ShroudRelic", 2)]),
        new("wall-of-fire", 30, 155, 18, "magicalFireDamage", 45, 220, 27,
            [Fire10, ManaCost5, MagicCrit5, Fire5, "wall-of-fire-roaring-wall"], "c7e78ffd-9b24-50c5-8bc8-e26c885eddc9",
            [("Material_T5_Amethyst", 1), ("Material_T5_Obsidian", 2), ("Material_T5_ChitinPowder", 2), ("Material_T3_ShroudAdhesive", 1)],
            [("Material_T6_Gold_Bar", 2), ("Material_T6_Green_Vitriol_Dust", 4), ("Material_T6_Aquamarine_Dust", 3)]),
        new("meteor-swarm", 46, 300, null, null, 50, 390, null,
            [Fire10, ManaCost5, MagicCrit5, Fire5, "meteor-swarm-fifth-meteor"], "3b459d6b-409c-5e8c-ac75-6cbedefc5f7d",
            [("Material_T7_Moonstone", 2), ("Material_T7_Diamond_Dust", 2), ("Material_T7_LavaPlant_Magma_Gel", 3), ("Material_T7_Celesthium_Bar", 1)],
            [("Material_T7_LavaPlant_Magma_Gel", 10), ("Material_T7_Celesthium_Bar", 2), ("Material_T7_Sparkling_Dust", 3)]),
    ];

    private static readonly string[] StatusBlocks = ["moonbeam-dazzle", "flaming-sphere-scorch", "wall-of-fire-inferno",
        "shocking-darts-shocked", "venom-darts-venom", "frost-darts-frozen"];

    /// <summary>A perk of <see cref="Spell.Perks"/>: a GUID as is, a game perk's name ("Perk_...") from the game's perks, else this mod's block.</summary>
    private static Guid PerkGuid(object perk, string who) => perk switch
    {
        Guid g => g,
        string name when name.StartsWith("Perk_", StringComparison.Ordinal) =>
            Assert.NotNull(Content.Perks.Get(name), $"{who}: the game's perk {name}").Guid,
        string name => Assert.NotNull(Blocks.Find(name, Mod), $"{who}: perk block {name}").Guid,
        _ => throw new ArgumentException($"{who}: a perk is a GUID or a name"),
    };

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
                Assert.Equal((double)mana, data.Get("impactValues.ManaCost").Number, $"{name}: actual mana");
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
                Assert.Equal(PerkGuid(spell.Perks[i], name), data.Get($"perkReferences[{i}]").Guid, $"{name}: perk {i}");
            }
        }
    }

    // ------------------------------------------------------------------------------------------------ the delivery's parts -----

    [KilnTest]
    public void The_darts_bolts_and_rays_fly_as_the_design_says()
    {
        var missile = Assert.NotNull(Handle("magic-missile").Block.Delivery as ProjectileBlock, "Magic Missile flies as a projectile");
        Assert.Equal(1, missile.Count, "Magic Missile: one dart a release, held like Bonestorm");
        Assert.NotNull(missile.Homing, "Magic Missile: they curve toward the target");
        var blast = Assert.NotNull(Handle("eldritch-blast").Block.Delivery as ProjectileBlock, "Eldritch Blast flies as a projectile");
        Assert.Equal(1, blast.Count, "Eldritch Blast: one bolt");
        var ray = Assert.NotNull(Handle("scorching-ray").Block.Delivery as ProjectileBlock, "Scorching Ray flies as a projectile");
        Assert.Equal(3, ray.Count, "Scorching Ray: three rays");
        Assert.True(ray.Spread > 0, "Scorching Ray: they fan out");
        // 0.3.0: each dart flies as Magic Missile's does; only its hit, its status and its look are its element's
        foreach (var name in new[] { "frost-darts", "fire-darts", "shocking-darts", "venom-darts" })
        {
            var dart = Assert.NotNull(Handle(name).Block.Delivery as ProjectileBlock, $"{name} flies as a projectile");
            Assert.Equal(missile.Count, dart.Count, $"{name}: one dart a release, as Magic Missile");
            Assert.Equal((double)missile.Speed, (double)dart.Speed, $"{name}: Magic Missile's speed");
            Assert.NotNull(dart.Homing, $"{name}: they curve toward the target");
        }
    }

    [KilnTest]
    public void Moonbeam_and_Call_Lightning_fall_where_the_caster_aims()
    {
        var moon = Assert.NotNull(Handle("moonbeam").Block.Delivery as ZoneBlock, "Moonbeam is a zone");
        Assert.Equal(PlaceAt.Aim, moon.At, "Moonbeam: at the aim point");
        Assert.Equal(10.0, moon.Seconds, "Moonbeam: ten seconds");
        var storm = Assert.NotNull(Handle("call-lightning").Block.Delivery as ZoneBlock, "Call Lightning is a zone");
        Assert.Equal(PlaceAt.Aim, storm.At, "Call Lightning: at the aim point");
        Assert.Equal(12.0, storm.Seconds, "Call Lightning: twelve seconds");
        Assert.Equal(1.5, storm.TickEvery, "Call Lightning: a strike every second and a half");
        Assert.Equal(GreaterEvocation.StormTickMs, (long)(storm.TickEvery * 1000), "the C# picks on the zone's own tick");
        Assert.True(GreaterEvocation.StrikeWindowMs < GreaterEvocation.StormTickMs && GreaterEvocation.SkyRetryMs < GreaterEvocation.StormTickMs,
            "a tick's calls are one tick, and the sky's second look is done before the next one");
    }

    /// <summary>0.3.0: each bolt (and the Eternal's fork) stuns every foe within 2.5 m of the one it strikes for a second; bosses shrug it off and a
    /// creature stunned again soon is stunned for less.</summary>
    [KilnTest]
    public void Call_Lightning_stuns_the_foes_around_each_bolt()
    {
        var spell = Handle("call-lightning").Block;
        var storm = Assert.NotNull(spell.Delivery as ZoneBlock, "Call Lightning is a zone");
        var stun = Assert.NotNull(Blocks.Find("call-lightning-stun", Mod) as BlockHandle<StatusBlock>, "the stun").Block;
        Assert.Equal(StatusControl.Stun, stun.Controls, "a Stun");
        Assert.Equal(1.0, stun.Seconds, "a second");
        Assert.True(stun.Description?.Contains("a player cannot move") == true, "its text says what it does to a player");
        foreach (var (what, effects) in new[] { ("the bolt", storm.Effects), ("the fork", Assert.NotNull(spell.Eternal?.OnHit, "the fork")) })
        {
            var hit = Assert.NotNull(effects.Single().Inline, what);
            Assert.True(hit.Run is not null, $"{what}: only the picked foe (the native)");
            var area = Assert.NotNull(hit.Area, $"{what}: an area around the foe it strikes");
            Assert.InRange(area.Radius, 2.499, 2.501, $"{what}: 2.5 m");
            Assert.Equal(AreaAffects.Enemies, area.Affects, $"{what}: foes only");
            Assert.True(area.Effects.Single().Inline?.Applies?.Status.Name?.EndsWith("call-lightning-stun") == true, $"{what}: stuns");
        }
    }

    [KilnTest]
    public void The_sphere_moves_and_the_wall_is_a_line()
    {
        var sphere = Assert.NotNull(Handle("flaming-sphere").Block.Delivery as ZoneBlock, "Flaming Sphere is a zone");
        Assert.Equal(15.0, sphere.Seconds, "Flaming Sphere: fifteen seconds");
        Assert.Equal(PlaceAt.Aim, sphere.At, "Flaming Sphere: starts at the aim point");
        var moves = Assert.NotNull(sphere.Moves, "Flaming Sphere moves");
        Assert.Equal(ZoneToward.NearestEnemy, moves.Toward, "Flaming Sphere: toward the nearest foe");
        Assert.InRange(moves.Speed, 2.0, 6.0, "Flaming Sphere: rolls, no faster than a running player");
        Assert.InRange(moves.SeekRange, 10.0, 30.0, "Flaming Sphere: seeks foes near it");
        Assert.Equal(0.25, sphere.TickEvery, "Flaming Sphere: a step and a hit every quarter second (short steps: the orb rolls)");
        var wall = Assert.NotNull(Handle("wall-of-fire").Block.Delivery as ZoneBlock, "Wall of Fire is a zone");
        Assert.Equal(AreaShape.Line, wall.Shape, "Wall of Fire: a line");
        Assert.Equal(15.0, wall.Length, "Wall of Fire: fifteen metres");
        Assert.True(wall.Width > 0 && wall.Width < wall.Length, "Wall of Fire: a line, longer than it is wide");
        // 0.3.0: a wall where the caster aims, across the way they face, level, on the ground (Kiln 0.2.0-dev.33.23's walls)
        Assert.Equal(PlaceAt.Aim, wall.At, "Wall of Fire: at the aim point");
        Assert.True(wall.GroundAim, "Wall of Fire: on the floor under the aim, or not at all");
        Assert.True(wall.OnFail is { Count: 0 }, "Wall of Fire: no aim, no wall in front of the caster");
        Assert.True(wall.Across, "Wall of Fire: across the way the caster faces");
        Assert.Equal(ZoneFacing.Level, wall.Facing, "Wall of Fire: level whatever the aim's pitch");
        Assert.True(wall.FollowsGround, "Wall of Fire: each stretch on the ground under it");
        Assert.InRange(wall.MaxGroundOffset ?? ZoneBlock.DefaultGroundOffset, 5.999, 6.001, "Wall of Fire: ground up to 6 m above or below");
        Assert.Equal(CastAim.Ground, Handle("wall-of-fire").Block.Cast.Aim, "Wall of Fire: a ground cursor");
        Assert.Equal(15.0, wall.Seconds, "Wall of Fire: fifteen seconds");
    }

    [KilnTest]
    public void Meteor_Swarm_is_cast_on_the_caster_and_its_meteors_are_the_natives()
    {
        Assert.NotNull(Handle("meteor-swarm").Block.Delivery as SelfBlock, "Meteor Swarm: a cast on the caster, whose effect is the native");
        Assert.True(GreaterEvocation.EternalMeteors == GreaterEvocation.Meteors + 1, "the Eternal's signature adds one meteor");
        Assert.InRange(GreaterEvocation.EternalMeteorDamage / GreaterEvocation.MeteorDamage, 1.4, 1.6, "the Eternal's meteors hit about 1.5x harder");
    }

    /// <summary>The meteors are this mod's own: they fall at a slant for well under a second, and the fall's rotation turns its up (the way
    /// the trail leaves) back up the path.</summary>
    [KilnTest]
    public void The_meteors_fall_at_a_slant_with_their_trail_behind_them()
    {
        Assert.InRange(GreaterEvocation.MeteorFallMs, 400, 1000, "a meteor falls in under a second");
        var slant = Math.Atan2(GreaterEvocation.FallHeight, GreaterEvocation.FallSide) * 180 / Math.PI;
        Assert.InRange(slant, 55.0, 80.0, "a meteor comes down at a slant, not straight down and not flat");
        var back = Vector3.Normalize(new Vector3(0.35f, 0.9f, -0.2f));
        var up = Vector3.Transform(Vector3.UnitY, GreaterEvocation.UpTo(back));
        Assert.True(Vector3.Distance(up, back) < 0.001f, "the fall's up points back along its path");
        Assert.True(Vector3.Distance(Vector3.Transform(Vector3.UnitY, GreaterEvocation.UpTo(Vector3.UnitY)), Vector3.UnitY) < 0.001f, "straight up stays");
    }

    // ------------------------------------------------------------------------------------------------------ the C# -----

    /// <summary>The C# finds the spells by item ids it derives from the block names: they must be the items the blocks made.</summary>
    [KilnTest]
    public void The_item_ids_the_code_derives_are_the_blocks_items()
    {
        foreach (var spell in Spells)
        {
            var handle = Handle(spell.Name);
            Assert.Equal(handle.Id, GreaterEvocation.ItemOf(spell.Name).Value, $"{spell.Name}: the ammo item");
            Assert.Equal(Assert.NotNull(handle.Eternal, $"{spell.Name}: its Eternal").Id, GreaterEvocation.ItemOf(spell.Name + "-eternal").Value,
                $"{spell.Name}: the Eternal's item");
        }
    }

    /// <summary>An Eternal's volley without its perk is its ammo spell's (count and spread), and the perk adds to it.</summary>
    [KilnTest]
    public void Every_Eternal_volley_matches_its_ammo_spell()
    {
        Assert.Equal(3, GreaterEvocation.Volleys.Length, "three spells fire volleys");
        foreach (var volley in GreaterEvocation.Volleys)
        {
            var ammo = Assert.NotNull(Handle(volley.Spell).Block.Delivery as ProjectileBlock, $"{volley.Spell}: a projectile");
            Assert.Equal(ammo.Count, volley.Base, $"{volley.Spell}: the Eternal fires what the ammo spell fires");
            if (ammo.Count > 1) Assert.Equal((double)ammo.Spread, (double)volley.Spread, $"{volley.Spell}: at the same spread");
            Assert.True(volley.Extra >= 1, $"{volley.Spell}: the signature perk adds to it");
        }
    }

    /// <summary>The signature perks name their hidden attribute by GUID; the attribute the mod defines must have that GUID.</summary>
    [KilnTest]
    public void Every_signature_perk_names_the_GUID_of_the_attribute_the_code_reads()
    {
        foreach (var spell in Spells.Where(s => s.Attribute != null))
        {
            var attribute = Assert.NotNull(Attributes.FindMod($"{Mod}:{spell.Name}-signature"),
                $"{spell.Name}: the signature attribute (GreaterEvocation.Register(this) in OnLoad)");
            Assert.Equal(Guid.Parse(spell.Attribute!), attribute.Guid, $"{spell.Name}: the attribute's GUID the perk grants");
            Assert.True(!attribute.Shown, $"{spell.Name}: the attribute is hidden");
            Assert.Equal(GreaterEvocation.SignatureName(spell.Name), attribute.DisplayName, $"{spell.Name}: named as its perk");
        }
    }

    [KilnTest]
    public void A_zone_signature_is_decided_once_for_the_zone()
    {
        const uint zone = 0x5e_0001u;
        var caster = new EntityId(0x7fff_fe00u);
        GreaterEvocation.RememberZone(zone, caster, true, 1_000);
        Assert.True(GreaterEvocation.ZoneHas(zone, caster, 12_000), "the first foe can arrive eleven seconds later");
        Assert.True(!GreaterEvocation.ZoneHas(zone + 1, caster, 12_000), "a different zone gets nothing");
        Assert.True(!GreaterEvocation.ZoneHas(zone, new EntityId(2), 12_000), "a different caster gets nothing");
        Assert.True(!GreaterEvocation.ZoneHas(zone, caster, 1_001 + GreaterEvocation.ZoneLifeMs), "the old cast expires");
        GreaterEvocation.RememberZone(zone, caster, true, 30_000);
        GreaterEvocation.RememberZone(zone, caster, false, 31_000);
        Assert.True(!GreaterEvocation.ZoneHas(zone, caster, 32_000), "no stale bonus on reuse");
    }

    [KilnTest]
    public void The_volley_bonus_preserves_cancellations_and_other_bonus_projectiles()
    {
        foreach (var volley in GreaterEvocation.Volleys)
        {
            Assert.Equal(0, volley.WithBonus(0), "a canceled release stays canceled");
            Assert.Equal(volley.Base + 1 + volley.Extra, volley.WithBonus(volley.Base + 1), "another bonus stacks");
            Assert.Equal(ReleaseEvent.MaxCount, volley.WithBonus(ReleaseEvent.MaxCount), "the game caps the count");
        }
    }

    /// <summary>Call Lightning's zone reaches every foe each tick: the first tick strikes nobody (the pick needs a tick), then only the picked
    /// foe takes the bolt and the picked second foe the fork, each once a tick, and a tick 1.5 s on starts afresh.</summary>
    [KilnTest]
    public void Call_Lightning_strikes_the_picked_foe_once_a_tick_and_forks_once()
    {
        const uint zone = 0xca11_0001u;
        var caster = new EntityId(0x7fff_fe00u);
        var a = new EntityId(0x7fff_fe01u);
        var b = new EntityId(0x7fff_fe02u);
        var c = new EntityId(0x7fff_fe03u);
        var at = Vector3.Zero;
        try
        {
            Assert.True(!GreaterEvocation.TakeStrike(zone, caster, a, at, 1_000, fork: false, pick: false), "the first tick: no bolt picked yet");
            Assert.True(!GreaterEvocation.TakeStrike(zone, caster, b, at, 1_000, fork: false, pick: false), "nor for the second foe");
            GreaterEvocation.SetNext(zone, a, b);
            Assert.True(!GreaterEvocation.TakeStrike(zone, caster, b, at, 2_500, fork: false, pick: false), "the next tick: not the foe that was not picked");
            Assert.True(GreaterEvocation.TakeStrike(zone, caster, a, at, 2_500, fork: false, pick: false), "the picked foe takes the bolt");
            Assert.True(!GreaterEvocation.TakeStrike(zone, caster, a, at, 2_500, fork: false, pick: false), "once a tick");
            Assert.True(!GreaterEvocation.TakeStrike(zone, caster, a, at, 2_500, fork: true, pick: false), "the fork never goes to the foe it did not pick");
            Assert.True(GreaterEvocation.TakeStrike(zone, caster, b, at, 2_500, fork: true, pick: false), "the fork goes to the second foe");
            Assert.True(!GreaterEvocation.TakeStrike(zone, caster, b, at, 2_500, fork: true, pick: false), "one fork a tick");
            Assert.True(!GreaterEvocation.TakeStrike(zone, caster, a, at, 3_000, fork: false, pick: false), "half a second later is still the same tick");
            Assert.True(!GreaterEvocation.TakeStrike(zone, caster, a, at, 4_000, fork: false, pick: false), "a tick with no pick strikes nobody");
            Assert.True(!GreaterEvocation.TakeStrike(zone + 1, caster, c, at, 4_000, fork: false, pick: false), "another storm counts for itself");
        }
        finally { GreaterEvocation.Forget(caster); }
    }

    [KilnTest]
    public void Call_Lightning_defers_only_unloaded_sky()
    {
        Assert.Null(GreaterEvocation.SkyVisibility(new(false, "NotLoaded", false, null)), "retry loading sky");
        Assert.True(GreaterEvocation.SkyVisibility(new(true, null, true, null)) == true, "clear sky");
        Assert.True(GreaterEvocation.SkyVisibility(new(true, null, false, null)) == false, "solid roof");
        Assert.True(GreaterEvocation.SkyVisibility(new(false, "Budget", false, null)) == false, "refused query");
        Assert.True(GreaterEvocation.SkyVisibility(new(false, "OutOfGrid", false, null)) == false, "missing world");
    }

    /// <summary>The pick: one foe at random for the bolt, another for the fork, never the same one twice, none when none is under the sky.</summary>
    [KilnTest]
    public void Call_Lightning_picks_at_random_and_never_twice()
    {
        var a = new EntityId(0x7fff_fe01u);
        var b = new EntityId(0x7fff_fe02u);
        var c = new EntityId(0x7fff_fe03u);
        var random = new Random(7);
        Assert.Equal(EntityId.None, GreaterEvocation.Choose([], fork: true, random).Strike, "nobody under the sky: no bolt");
        Assert.Equal(EntityId.None, GreaterEvocation.Choose([a], fork: true, random).Fork, "one foe: no fork");
        var struck = new System.Collections.Generic.HashSet<EntityId>();
        for (var i = 0; i < 200; i++)
        {
            var (strike, fork) = GreaterEvocation.Choose([a, b, c], fork: true, random);
            Assert.True(strike != fork && !fork.IsNone, "the fork goes to another foe");
            struck.Add(strike);
            Assert.Equal(EntityId.None, GreaterEvocation.Choose([a, b, c], fork: false, random).Fork, "no perk: no fork");
        }
        Assert.Equal(3, struck.Count, "every foe gets struck sometimes");
    }

    /// <summary>The meteors: the first on the aim point, the rest on a ring around it, each at its own spot.</summary>
    [KilnTest]
    public void The_meteors_fall_on_the_aim_point_and_a_ring_around_it()
    {
        foreach (var count in new[] { GreaterEvocation.Meteors, GreaterEvocation.EternalMeteors })
        {
            var spots = Enumerable.Range(0, count).Select(i => GreaterEvocation.RingSpot(i, count, 0.7)).ToList();
            Assert.Equal((0.0, 0.0), spots[0], "the first on the aim point");
            foreach (var (x, z) in spots.Skip(1))
                Assert.InRange(Math.Sqrt(x * x + z * z), GreaterEvocation.MeteorRing - 0.001, GreaterEvocation.MeteorRing + 0.001, "the others on the ring");
            Assert.Equal(count, spots.Distinct().Count(), $"{count} meteors, {count} spots");
        }
        // two ring meteors never land in each other's blast
        var (x1, z1) = GreaterEvocation.RingSpot(1, GreaterEvocation.EternalMeteors, 0);
        var (x2, z2) = GreaterEvocation.RingSpot(2, GreaterEvocation.EternalMeteors, 0);
        Assert.True(Math.Sqrt((x1 - x2) * (x1 - x2) + (z1 - z2) * (z1 - z2)) > 2 * GreaterEvocation.MeteorRadius, "the ring's blasts do not overlap");
    }

    /// <summary>A meteor hits as in 0.3.0: with the game's own Fireball explosion, of which only the picture and the sound are gone.</summary>
    [KilnTest]
    public void A_meteors_blast_is_the_games_Fireball_without_its_look_and_sound()
    {
        var game = Assert.NotNull(Content.Templates.Get(Explosions.CarrierFor(ExplosionLook.Fireball, GreaterEvocation.MeteorRadius)!.Value.Template));
        var own = Assert.NotNull(Content.Templates.Get(GreaterEvocation.MeteorBlast), "the mod's copy");
        Assert.True(own.Guid != game.Guid, "a copy, the game's keeps its look");
        Assert.Equal(Guid.Empty, own.Get("VfxComponentResource.vfx").Guid, "nothing to see");
        Assert.Equal(Guid.Empty, own.Get("OnDestroy.sfx").Guid, "nothing to hear");
    }

    /// <summary>The meteors apply the game's Burning: the GUID the code gives is the buff 0x25e2886a, which the game has.</summary>
    [KilnTest]
    public void The_meteors_burn_with_the_games_Burning()
    {
        Assert.Equal(GreaterEvocation.BurningId, BuffId.Of(GreaterEvocation.Burning).Value, "the GUID is the Burning buff's id");
        Assert.NotNull(Content.Buffs.Get("0x25e2886a"), "the game has the buff 0x25e2886a");
        // its name: only where a source has one (a dedicated server without a catalog of the owner's game only derives "Buff 25e2886a")
        var burning = (BuffId)GreaterEvocation.BurningId;
        if (burning.DisplayNameSource != DisplayNameSource.Derived)
            Assert.Equal("Burning", burning.DisplayName, "the game's buff 0x25e2886a is Burning");
    }
}
