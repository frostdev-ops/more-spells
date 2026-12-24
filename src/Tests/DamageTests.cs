// SPDX-License-Identifier: MIT
// Lab tests of the damage lane (evocation + necromancy): `kiln test more-spells`. They read back what the blocks became in the
// running game's data: the item, its level, mana and power, the damage kind, the recipe at the Alchemist, the statuses. They
// cannot see anything drawn or done by an effect. Three run the lane's C# directly: Prismatic Spray's roll, Disintegrate's kill mark and
// its dig's base check. The 32.37 parts are read back as the blocks the mod defined (typed: the healing cut, the stun controls, Ice
// Storm's onStart burst, Disintegrate's dig, the capped mana refunds, the perks that can't set each other off) and, for the dig, as the
// program Kiln lowered it to. Each spell's eternal twin is checked as the game's data holds
// it: Legendary, one per stack, five perks (four stat perks and the signature perk block last), its own mana and power, its recipe.
// One live check, off unless LIVE_TESTS is defined, puts Faerie Fire's status on a creature.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
#if LIVE_TESTS
using System.Threading.Tasks;
#endif
using Kiln;
using Kiln.Testing;
using Assert = Kiln.Testing.Assert;

namespace MoreSpells;

public sealed class DamageTests
{
    private const string Mod = "more-spells";
    private const long Alchemist = 0xc86873f9L;
    private static string G(string block) => $"{Mod}.{block}";

    /// <param name="Name">The spell's block.</param>
    /// <param name="Level">Its item level.</param>
    /// <param name="Mana">Its mana cost.</param>
    /// <param name="Power">The main hit's number (the tooltip's), or null when the first damage is a flat tick.</param>
    /// <param name="Kind">The game's damage field that holds the main hit.</param>
    /// <param name="Needs">What the Alchemist takes, item and count.</param>
    private sealed record Spell(string Name, int Level, int Mana, int? Power, string? Kind, params (string Item, int Count)[] Needs);

    private static readonly Spell[] Spells =
    [
        // evocation
        new("ray-of-frost", 6, 40, 30, "magicalIceDamage", ("Material_T1_Salt", 2), ("Material_T1_Resin", 2), ("Material_T1_MushroomDrop_ShroudLiquid", 1)),
        new("thunderclap", 12, 48, 45, "magicalLightningDamage", ("Material_T2_Amber", 2), ("Material_T2_Glow_Dust", 2), ("Material_T2_CorruptedBoarTusk", 1)),
        new("burning-hands", 13, 54, 52, "magicalFireDamage", ("Material_T2_Amber", 2), ("Material_T2_Glow_Dust", 1), ("Material_T2_CorruptedBoarTusk", 2)),
        new("thunderwave", 14, 65, 56, "magicalLightningDamage", ("Material_T2_Amber", 3), ("Material_T2_Glow_Dust", 2), ("Material_T2_CorruptedBoarTusk", 2)),
        new("frost-shard", 12, 58, 48, "magicalIceDamage", ("Material_T2_Amber", 2), ("Material_T2_CorruptedBoarTusk", 1), ("Material_T1_Salt", 3)),
        // 0.3.0: the splash's ice is the main hit (its area is the delivery's first damage)
        new("drenching-orb", 13, 50, 30, "magicalIceDamage", ("Material_T1_Salt", 2), ("Material_T2_Glow_Dust", 2), ("Material_T2_Amber", 1)),
        new("faerie-fire", 14, 56, null, null, ("Material_T2_Glow_Dust", 3), ("Material_T2_Amber", 1), ("Material_T2_CorruptedBoarTusk", 1)),
        new("shatter", 16, 80, 80, "magicalLightningDamage", ("Material_T3_Bronze_Bar", 1), ("Material_T3_Fossilized_Bone_Dust", 2), ("Material_T3_Ammoniak_Gland", 2)),
        new("lightning-bolt", 22, 108, 95, "magicalLightningDamage", ("Material_T4_Lapislazuli", 2), ("Material_T4_Nitrate", 2), ("Material_T4_Sulfur", 1)),
        // the opening burst (onStart) is the main hit; the ticks after it are flat
        new("ice-storm", 24, 135, 60, "magicalIceDamage", ("Material_T4_Lapislazuli", 2), ("Material_T4_FellMist", 1), ("Material_T4_Nitrate", 1)),
        new("cone-of-cold", 29, 140, 110, "magicalIceDamage", ("Material_T5_Amethyst", 2), ("Material_T5_Obsidian", 1), ("Material_T5_ChitinPowder", 2), ("Material_T3_ShroudAdhesive", 1)),
        // the hit starts as fire and PrismaticRoll moves it onto a random element when the spell runs
        new("prismatic-spray", 37, 185, 160, "magicalFireDamage", ("Material_T6_Gold_Bar", 1), ("Material_T6_Green_Vitriol_Dust", 2), ("Material_T6_Aquamarine_Dust", 2)),
        // since 0.3.0 an aura (a status's flat ticks): no hit of its own
        new("sunburst", 46, 245, null, null, ("Material_T7_Moonstone", 2), ("Material_T7_Diamond_Dust", 2), ("Material_T7_LavaPlant_Magma_Gel", 2), ("Material_T7_Celesthium_Bar", 1)),
        // necromancy
        new("chill-touch", 8, 36, 32, "magicalFogDamage", ("Material_T1_MushroomDrop_ShroudLiquid", 2), ("Material_T1_Bonemeal", 2), ("Material_T1_Salt", 1)),
        new("heat-metal", 16, 68, 25, "magicalFireDamage", ("Material_T3_Bronze_Bar", 1), ("Material_T3_Ammoniak_Gland", 2), ("Material_T3_Fossilized_Bone_Dust", 1)),
        new("void-hunger", 30, 155, null, null, ("Material_T5_Amethyst", 2), ("Material_T5_Obsidian", 2), ("Material_T3_ShroudAdhesive", 2), ("Material_T5_ChitinPowder", 1)),
        new("disintegrate", 38, 195, 190, "magicalFogDamage", ("Material_T6_Gold_Bar", 1), ("Material_T6_Green_Vitriol_Dust", 3), ("Material_T6_Aquamarine_Dust", 1)),
        new("circle-of-death", 47, 260, 175, "magicalFogDamage", ("Material_T7_Moonstone", 2), ("Material_T7_Diamond_Dust", 3), ("Material_T7_Celesthium_Bar", 2)),
    ];

    /// <summary>The statuses the lane owns and how long each lasts (the game's own buffs are checked by the block's load).</summary>
    private static readonly (string Name, double Seconds)[] Statuses =
    [
        ("faerie-fire-glow", 2.5), ("faerie-fire-exposed", 6),
        ("prismatic-spray-shock", 3), ("prismatic-spray-venom", 6), ("prismatic-spray-withering", 6),
        ("heat-metal-scorch", 10), ("heat-metal-disarmed", 4), ("void-hunger-drag", 2),
        ("chill-touch-withered", 6), ("ray-of-frost-brittle", 4), ("thunderwave-stun", 1), ("shatter-cracked", 6), ("ice-storm-frozen", 1.5),
        ("cone-of-cold-freeze", 2), ("cone-of-cold-deep-freeze", 2), ("sunburst-stun", 2), ("sunburst-aura", 15), ("sunburst-healing-light-aura", 15),
        ("thunderclap-static", 1), ("void-hunger-fed", 10), ("drenching-orb-soaked", 10), ("drenching-orb-drenched", 10),
    ];

    /// <param name="Name">The spell's block; its eternal twin is <c>Name-eternal</c>.</param>
    /// <param name="Mana">The Eternal cost before perks.</param>
    /// <param name="Tier">The spell's tier (its recipe's materials, and the rare ones the twin adds).</param>
    /// <param name="Power">The twin's main hit, or null when the spell has none to make bigger (a flat tick, or no damage).</param>
    /// <param name="Stats">The first four perks: the game's, by name.</param>
    /// <param name="Signature">The fifth perk: this mod's perk block.</param>
    private sealed record Eternal(string Name, int Tier, int Mana, int? Power, string[] Stats, string Signature);

    private static readonly Eternal[] Eternals =
    [
        new("ray-of-frost", 1, 48, 36, ["Perk_DamageMod_Ice_All_Magical_5", "Perk_Mana_Cost_Mod_4", "Perk_Increase_Crit_Chance_Magic_2", "Perk_Increase_Crit_Damage_T1"], "ray-of-frost-deep-freeze"),
        new("thunderclap", 2, 58, 54, ["Perk_DamageMod_Lightning_All_Magical_5", "Perk_Mana_Cost_Mod_4", "Perk_Increase_Crit_Chance_Magic_3", "Perk_Increase_Crit_Damage_T2"], "thunderclap-static-charge"),
        new("burning-hands", 2, 64, 62, ["Perk_DamageMod_Fire_All_Magical_5", "Perk_Mana_Cost_Mod_4", "Perk_Increase_Crit_Chance_Magic_3", "Perk_Increase_Crit_Damage_T2"], "burning-hands-spreading-fire"),
        new("thunderwave", 2, 76, 66, ["Perk_DamageMod_Lightning_All_Magical_5", "Perk_Mana_Cost_Mod_4", "Perk_Increase_Crit_Chance_Magic_3", "Perk_Increase_Crit_Damage_T2"], "thunderwave-ringing-ears"),
        new("frost-shard", 2, 70, 57, ["Perk_DamageMod_Ice_All_Magical_5", "Perk_Mana_Cost_Mod_4", "Perk_Increase_Crit_Chance_Magic_3", "Perk_Increase_Crit_Damage_T2"], "frost-shard-splinters"),
        new("drenching-orb", 2, 60, 36, ["Perk_DamageMod_Ice_All_Magical_5", "Perk_Mana_Cost_Mod_4", "Perk_Increase_Crit_Chance_Magic_3", "Perk_Increase_Crit_Damage_T2"], "drenching-orb-deep-soak"),
        // no damage of its own: mana, health and stamina, not damage or crits
        new("faerie-fire", 2, 66, null, ["Perk_Mana_Cost_Mod_5", "Perk_Max_Adder_Mana_T2", "Perk_Max_Adder_Health_T2", "Perk_Max_Adder_Stamina_T2"], "faerie-fire-exposed-mark"),
        new("shatter", 3, 94, 94, ["Perk_DamageMod_Lightning_All_Magical_5", "Perk_Mana_Cost_Mod_5", "Perk_Increase_Crit_Chance_Magic_4", "Perk_Increase_Crit_Damage_T3"], "shatter-crack"),
        new("lightning-bolt", 4, 128, 112, ["Perk_DamageMod_Lightning_All_Magical_10", "Perk_Mana_Cost_Mod_5", "Perk_Increase_Crit_Chance_Magic_4", "Perk_Increase_Crit_Damage_T4"], "lightning-bolt-fork"),
        new("ice-storm", 4, 160, 72, ["Perk_DamageMod_Ice_All_Magical_10", "Perk_Mana_Cost_Mod_5", "Perk_Increase_Crit_Chance_Magic_4", "Perk_Increase_Crit_Damage_T4"], "ice-storm-flash-freeze"),
        new("cone-of-cold", 5, 164, 130, ["Perk_DamageMod_Ice_All_Magical_10", "Perk_Mana_Cost_Mod_5", "Perk_Increase_Crit_Chance_Magic_5", "Perk_Increase_Crit_Damage_T5"], "cone-of-cold-shatter"),
        new("prismatic-spray", 6, 215, 188, ["Perk_DamageMod_Fire_All_Magical_10", "Perk_DamageMod_Ice_All_Magical_10", "Perk_DamageMod_Lightning_All_Magical_10", "Perk_DamageMod_Fog_All_Magical_10"], "prismatic-spray-second-colour"),
        new("sunburst", 7, 285, null, ["Perk_DamageMod_Fire_All_Magical_10", "Perk_Mana_Cost_Mod_6", "Perk_Increase_Crit_Chance_Magic_6", "Perk_Increase_Crit_Damage_T7"], "sunburst-healing-light"),
        new("chill-touch", 1, 42, 38, ["Perk_DamageMod_Fog_All_Magical_5", "Perk_Mana_Cost_Mod_4", "Perk_Increase_Crit_Chance_Magic_2", "Perk_Increase_Crit_Damage_T1"], "chill-touch-life-taken"),
        new("heat-metal", 3, 80, 30, ["Perk_DamageMod_Fire_All_Magical_5", "Perk_Mana_Cost_Mod_5", "Perk_Increase_Crit_Chance_Magic_4", "Perk_Increase_Crit_Damage_T3"], "heat-metal-spreading-heat"),
        // flat ticks: nothing to make bigger on the zone, so the twin's strength is its bonus and perks
        new("void-hunger", 5, 195, null, ["Perk_DamageMod_Fog_All_Magical_10", "Perk_DamageMod_Ice_All_Magical_10", "Perk_Increase_Crit_Chance_Magic_5", "Perk_Mana_Cost_Mod_5"], "void-hunger-feast"),
        new("disintegrate", 6, 235, 225, ["Perk_DamageMod_Fog_All_Magical_10", "Perk_Mana_Cost_Mod_6", "Perk_Increase_Crit_Chance_Magic_5", "Perk_Increase_Crit_Damage_T6"], "disintegrate-reclaimed"),
        new("circle-of-death", 7, 305, 205, ["Perk_DamageMod_Fog_All_Magical_10", "Perk_Mana_Cost_Mod_6", "Perk_Increase_Crit_Chance_Magic_6", "Perk_Increase_Crit_Damage_T7"], "circle-of-death-last-breath"),
    ];

    /// <summary>The rare materials of a tier that an eternal's recipe takes besides 20 of its spell.</summary>
    private static readonly Dictionary<int, (string Item, int Count)[]> Rares = new()
    {
        [1] = [("Material_T1_Fog_Core01_ShroudCore", 2), ("Material_T1_KryptCrystal", 2)],
        [2] = [("Material_T2_Copper_Bar", 3), ("Material_T2_GiantCritterScales", 2)],
        [3] = [("Material_T3_Fog_Core02_ShroudNexus", 2), ("Material_T3_Bronze_Bar", 2)],
        [4] = [("Material_T4_ShroudHeart", 1), ("Material_T4_Iron_Bar", 3)],
        [5] = [("Material_T5_Silver_Bar", 3), ("Material_T5_Steel_Bar", 2)],
        [6] = [("Material_T6_Aquamarine", 2), ("Material_T6_Gold_Bar", 2), ("Material_T6_Fog_Core03_ShroudEminence", 1)],
        [7] = [("Material_T7_Diamond", 2), ("Material_T7_Celesthium_Bar", 3), ("Material_T7_Archaic_Core", 1)],
    };

    private static T Typed<T>(string name) where T : class, IBlock =>
        Assert.NotNull(Blocks.Find(name, Mod) as BlockHandle<T>, $"the {typeof(T).Name} block {name}").Block;

    [KilnTest]
    public void The_blocks_of_both_schools_loaded_with_no_errors()
    {
        var report = Blocks.Report().GetValueOrDefault(Mod);
        Assert.NotNull(report.Blocks, "the mod has blocks");
        Assert.True(report.Errors is { Count: 0 }, $"block errors: [{string.Join(" | ", report.Errors ?? [])}]");
        foreach (var spell in Spells) Assert.NotNull(Blocks.Find(spell.Name, Mod), $"block {spell.Name}");
        foreach (var (name, _) in Statuses) Assert.NotNull(Blocks.Find(name, Mod), $"status block {name}");
    }

    [KilnTest]
    public void Every_spell_is_an_item_at_the_level_and_mana_of_its_design()
    {
        foreach (var spell in Spells)
        {
            Assert.NotNull(Content.Items.Get(G(spell.Name)), $"{spell.Name}: the item");
            var data = Assert.NotNull(Content.ItemData.Get(G(spell.Name)), $"{spell.Name}: the item's data");
            Assert.Equal((double)spell.Level, data.Get("itemLevelRange.minLevel").Number, $"{spell.Name}: level");
            Assert.Equal((double)spell.Level, data.Get("itemLevelRange.maxLevel").Number, $"{spell.Name}: one level");
            // the tooltip's first row is the mana cost (Kiln.Blocks puts it first, then the charge time)
            Assert.Equal((double)spell.Mana, data.Get("impactValues.ManaCost").Number, $"{spell.Name}: actual mana");
            Assert.Equal((double)spell.Mana, data.Get("uiValues[0].value").Number, $"{spell.Name}: mana");
        }
    }

    [KilnTest]
    public void Every_spells_main_hit_is_its_power_in_the_kind_of_damage_of_its_design()
    {
        foreach (var spell in Spells.Where(s => s.Power != null))
        {
            var data = Assert.NotNull(Content.ItemData.Get(G(spell.Name)), $"{spell.Name}: the item's data");
            // the game's damage formula, as Kiln solves it (docs/kiln/modding/item-blocks.md, "What is derived")
            var made = (int)((float)(int)(10 * 0.15f * spell.Level + 10) * (float)data.Get("damageSetup.dmgMod").Number * (float)data.Get("damageSetup.speedMod").Number);
            Assert.InRange(made, spell.Power!.Value - 1, spell.Power.Value + 1, $"{spell.Name}: power");
            Assert.InRange(data.Get("damageSetup.distribution." + spell.Kind).Number, 0.999, 1.001, $"{spell.Name}: {spell.Kind}");
        }
    }

    [KilnTest]
    public void Every_spell_is_crafted_at_the_Alchemist_for_the_ingredients_of_its_tier_and_makes_twenty()
    {
        foreach (var spell in Spells)
        {
            var recipe = Assert.NotNull(Content.Recipes.Get(G(spell.Name) + ".recipe"), $"{spell.Name}: the registered recipe");
            Assert.Equal(Alchemist, recipe.Get("workshopId").Integer, $"{spell.Name}: the Alchemist");
            Assert.Equal(spell.Needs.Length, recipe.Inputs.Count, $"{spell.Name}: how many ingredients");
            foreach (var (item, count) in spell.Needs)
                Assert.True(recipe.Inputs.Contains(RecipeStack.Of(item, count)), $"{spell.Name}: {count} of {item}");
            Assert.Equal(1, recipe.Outputs.Count, $"{spell.Name}: one output");
            Assert.Equal(RecipeStack.Of(G(spell.Name), 20), recipe.Outputs[0], $"{spell.Name}: twenty charges");
        }
    }

    [KilnTest]
    public void The_statuses_are_statuses_of_the_game_and_last_what_the_design_says()
    {
        foreach (var (name, seconds) in Statuses)
        {
            var block = Assert.NotNull(Blocks.Find(name, Mod), $"the status block {name}");
            var buff = Assert.NotNull(Content.Buffs.Get(block.GameName), $"the game's buff for {name} ({block.GameName})");
            Assert.Equal(block.Guid, buff.Guid, name);
            Assert.Equal(seconds, buff.GetNumber("defaultLifeTime"), $"{name} lasts {seconds} s");
        }
    }

    [KilnTest]
    public void Every_spell_has_an_eternal_twin_that_is_Legendary_one_per_stack_with_an_item_of_its_own()
    {
        foreach (var e in Eternals)
        {
            var twin = G(e.Name + "-eternal");
            // the twin is no block of its own: the spell builder's eternal, on the spell's handle
            var handle = Assert.NotNull(Blocks.Find(e.Name, Mod) as SpellHandle, $"{e.Name}: a spell block");
            Assert.Equal(twin, Assert.NotNull(handle.Eternal, $"{e.Name}: the twin").GameName, $"{e.Name}: the twin's name");
            Assert.NotNull(Content.Items.Get(twin), $"{e.Name}: the twin's item");
            var data = Assert.NotNull(Content.ItemData.Get(twin), $"{e.Name}: the twin's data");
            var ammo = Assert.NotNull(Content.ItemData.Get(G(e.Name)), $"{e.Name}: the spell's data");
            // as the game's own eternals: an item of its own (it has no charges to spend), one per stack; the plain spell is the ammunition that stacks
            Assert.True(ammo.Get("maxStackSize").Number > 1, $"{e.Name}: the plain spell stacks as ammunition");
            Assert.Equal(1.0, data.Get("maxStackSize").Number, $"{e.Name}: the twin is one per stack");
            Assert.Equal("Legendary", data.Get("rarity").Name, $"{e.Name}: rarity");
            Assert.True((data.Get("flags").Name ?? "").Contains("HasPIDE"), $"{e.Name}: an item entity of its own, as the game's eternals ({data.Get("flags").Name})");
            var spell = Spells.Single(s => s.Name == e.Name);
            Assert.Equal((double)spell.Level, data.Get("itemLevelRange.minLevel").Number, $"{e.Name}: the twin's level");
            Assert.Equal((double)spell.Level, data.Get("itemLevelRange.maxLevel").Number, $"{e.Name}: one level");
            Assert.Equal((double)e.Mana, data.Get("impactValues.ManaCost").Number, $"{e.Name}: Eternal actual mana");
            Assert.Equal((double)e.Mana, data.Get("uiValues[0].value").Number, $"{e.Name}: Eternal mana");
        }
    }

    [KilnTest]
    public void Every_eternal_has_four_stat_perks_of_the_game_and_its_signature_perk_last()
    {
        foreach (var e in Eternals)
        {
            var data = Assert.NotNull(Content.ItemData.Get(G(e.Name + "-eternal")), $"{e.Name}: the twin's data");
            Assert.Equal(4, e.Stats.Length, $"{e.Name}: four stat perks in the design");
            Assert.Equal(4, e.Stats.Distinct().Count(), $"{e.Name}: four different stat perks");
            for (var i = 0; i < 4; i++)
            {
                var perk = Assert.NotNull(Content.Perks.Get(e.Stats[i]), $"{e.Name}: the game's perk {e.Stats[i]}");
                Assert.Equal(perk.Guid, data.Get($"perkReferences[{i}]").Guid, $"{e.Name}: perk {i} is {e.Stats[i]}");
            }
            var signature = Assert.NotNull(Blocks.Find(e.Signature, Mod), $"{e.Name}: the signature perk block {e.Signature}");
            Assert.Equal(signature.Guid, data.Get("perkReferences[4]").Guid, $"{e.Name}: the signature perk is last");
            Assert.NotNull(Content.Perks.Get(signature.GameName), $"{e.Name}: the signature perk is a perk of the game ({signature.GameName})");
            Assert.True(e.Signature.StartsWith(e.Name + "-"), $"{e.Name}: its perk block's name starts with the spell's");
        }
    }

    [KilnTest]
    public void Each_Eternal_has_its_own_main_hit_and_keeps_the_damage_kind()
    {
        foreach (var e in Eternals)
        {
            var spell = Spells.Single(s => s.Name == e.Name);
            if (e.Power == null)
            {
                Assert.True(spell.Power == null, $"{e.Name}: no main hit to scale on the twin, so none on the spell");
                continue;
            }
            var data = Assert.NotNull(Content.ItemData.Get(G(e.Name + "-eternal")), $"{e.Name}: the twin's data");
            // the same formula as the spell's own check, at the twin's level
            var made = (int)((float)(int)(10 * 0.15f * spell.Level + 10) * (float)data.Get("damageSetup.dmgMod").Number * (float)data.Get("damageSetup.speedMod").Number);
            Assert.InRange(made, e.Power.Value - 1, e.Power.Value + 1, $"{e.Name}: the twin's power");
            Assert.InRange(data.Get("damageSetup.distribution." + spell.Kind).Number, 0.999, 1.001, $"{e.Name}: {spell.Kind}");
            Assert.True(made > spell.Power!.Value, $"{e.Name}: stronger main hit");
        }
    }

    [KilnTest]
    public void Every_eternal_is_crafted_at_the_Alchemist_from_twenty_of_its_spell_and_the_rare_materials_of_its_tier()
    {
        foreach (var e in Eternals)
        {
            var recipe = Assert.NotNull(Content.Recipes.Get(G(e.Name + "-eternal") + ".recipe"), $"{e.Name}: the twin's registered recipe");
            Assert.Equal(Alchemist, recipe.Get("workshopId").Integer, $"{e.Name}: the Alchemist");
            var rares = Rares[e.Tier];
            Assert.Equal(rares.Length + 1, recipe.Inputs.Count, $"{e.Name}: how many ingredients");
            Assert.True(recipe.Inputs.Contains(RecipeStack.Of(G(e.Name), 20)), $"{e.Name}: twenty of the spell");
            foreach (var (item, count) in rares)
                Assert.True(recipe.Inputs.Contains(RecipeStack.Of(item, count)), $"{e.Name}: {count} of {item}");
            Assert.Equal(1, recipe.Outputs.Count, $"{e.Name}: one output");
            Assert.Equal(RecipeStack.Of(G(e.Name + "-eternal"), 1), recipe.Outputs[0], $"{e.Name}: one twin");
        }
    }

    /// <summary>Chill Touch's healing cut is a status that halves the heals its holder receives, for 6 s, put on by the bolt's hit.</summary>
    [KilnTest]
    public void Chill_Touch_halves_the_healing_its_target_receives_for_six_seconds()
    {
        var status = Typed<StatusBlock>("chill-touch-withered");
        Assert.Equal(6.0, status.Seconds, "six seconds");
        Assert.Equal(0, status.Modifies.Count, "Withered must not register a visible backpack stat");
        Assert.Equal(BuffId.Of(Assert.NotNull(Blocks.Find("chill-touch-withered", Mod), "Withered").Guid),
            HealingModifiers.Withered, "the healing penalty is bound to Withered");
        Assert.Equal(-0.5, HealingModifiers.WitheredShare, "healing received, -50%");
        var bolt = (ProjectileBlock)Typed<SpellBlock>("chill-touch").Delivery;
        var hit = Assert.NotNull(bolt.OnHit?.Select(r => r.Inline).FirstOrDefault(x => x?.Applies != null), "the hit that applies it");
        Assert.True(hit!.Applies!.Status.Name?.EndsWith("chill-touch-withered") == true, "the bolt puts the Withered status on what it hits");
    }

    [KilnTest]
    public void Wild_Bounty_grants_a_private_perk_while_the_Eternal_is_selected()
    {
        var marker = Assert.NotNull(Attributes.FindMod("more-spells:wild-bounty"), "the perk marker");
        Assert.False(marker.Shown, "the perk must not add a window to the backpack");
        var grant = Typed<PerkBlock>("goodberry-wild-bounty").Modifies.Single();
        Assert.Equal(marker.Guid, grant.Key.Attribute, "the perk grants only its own hidden marker");
        Assert.Equal(0.25, grant.Value, "Wild Bounty gives 25% more healing");
    }

    [KilnTest]
    public void Wild_Bounty_never_stacks_and_ends_on_switch_leave_or_world_change()
    {
        var one = new EntityId(1);
        var two = new EntityId(2);
        var active = new Dictionary<EntityId, double>();
        var shares = new HealingModifiers.WildBounty((entity, share) =>
        {
            active.Add(entity, share);
            return new RemoveShare(() => active.Remove(entity));
        });
        shares.Update(one, 0.25);
        shares.Update(one, 0.25);
        shares.Update(two, 0.25);
        Assert.Equal(0.25, active[one], "one share even if the same perk is reported twice");
        shares.Update(one, 0);
        Assert.True(!active.ContainsKey(one) && active.ContainsKey(two), "switching affects only the wearer");
        shares.Update(one, 0.25);
        shares.Remove(one);
        Assert.False(active.ContainsKey(one), "the player's share ends on leave");
        shares.Clear();
        Assert.Equal(0, active.Count, "no shares remain in the next world");
    }

    private sealed class RemoveShare(Action remove) : IDisposable
    {
        public void Dispose() => remove();
    }

    /// <summary>The freezes and stuns are statuses that stand a creature still (Controls: Stun), for as long as the design says.</summary>
    [KilnTest]
    public void The_stuns_are_Controls_Stun_statuses_that_the_spells_apply()
    {
        foreach (var (name, seconds) in new[] { ("cone-of-cold-freeze", 2.0), ("cone-of-cold-deep-freeze", 2.0), ("sunburst-stun", 2.0), ("thunderwave-stun", 1.0), ("ice-storm-frozen", 1.5) })
        {
            var status = Typed<StatusBlock>(name);
            Assert.Equal(StatusControl.Stun, status.Controls, $"{name}: controls");
            Assert.Equal(seconds, status.Seconds, $"{name}: seconds");
            Assert.True(!status.Modifies.ContainsKey(Stat.MoveSpeed), $"{name}: no move-speed of its own (a stun roots by itself)");
            // a Stun holds a creature still but only roots a player (PvP): the buff's text, which a stunned player reads, says so
            Assert.True(status.Description?.Contains("a player cannot move") == true, $"{name}: its text says what it does to a player ({status.Description})");
        }
        // Cone of Cold: the freeze is a one in four chance on its hit; Sunburst's opening flash stuns every enemy within its 8 m, once
        var cone = (ConeBlock)Typed<SpellBlock>("cone-of-cold").Delivery;
        var then = Assert.NotNull(cone.Effects.Select(r => r.Inline).First(x => x?.Damage != null)!.Then?.Select(r => r.Inline).FirstOrDefault(x => x?.Chance != null), "the freeze chance");
        Assert.Equal(0.25, then!.Chance!.Value, "one in four");
        Assert.True(then.Applies!.Status.Name?.EndsWith("cone-of-cold-freeze") == true, "it freezes");
        var sun = Assert.NotNull(Typed<SpellBlock>("sunburst").Delivery as SelfBlock, "Sunburst: on the caster");
        var flash = Assert.NotNull(sun.Effects.Single().Inline?.Area, "Sunburst's opening flash: an area");
        Assert.True(flash.Effects.Single().Inline?.Applies?.Status.Name?.EndsWith("sunburst-stun") == true, "it stuns");
        Assert.True(Typed<StatusBlock>("sunburst-aura").OnTick!.All(r => r.Inline?.Area?.Effects.All(e => e.Inline?.Applies == null) != false),
            "the aura's burns stun nothing: only the flash does, once");
        // the deep freeze's ice shatters when it thaws: an area on expire
        Assert.True(Typed<StatusBlock>("cone-of-cold-deep-freeze").OnExpire?.Any(r => r.Inline?.Area != null) == true, "the ice shatters on expire");
    }

    /// <summary>Sunburst is radiant: fire damage, with a golden light.</summary>
    [KilnTest]
    public void Sunburst_light_is_tinted_gold()
    {
        var aura = Typed<StatusBlock>("sunburst-aura");
        Assert.Equal("#ffd27a", Assert.NotNull(aura.Vfx, "the light the caster wears").Tint, "tint");
        var pulse = Assert.NotNull(aura.OnTick?.Single().Inline, "the aura's pulse");
        Assert.Null(pulse.Vfx, "no flash of its own each second: the light stays on");
        var burn = Assert.NotNull(pulse.Area?.Effects.Single().Inline, "the burn");
        Assert.Equal("#ffd27a", Assert.NotNull(burn.Vfx, "the burn's VFX").Tint, "tint");
    }

    /// <summary>0.3.0: Sunburst is a 15 s aura on the caster, built as Spirit Guardians: each second 35 flat fire, no flinch, to every enemy within 8 m of
    /// where the caster is now; a recast starts it over. Healing Light (code 14) is a second aura the Eternal's cast adds: 3 health a second to
    /// the caster for each enemy in the same 8 m.</summary>
    [KilnTest]
    public void Sunburst_is_an_aura_that_burns_every_enemy_near_the_caster_each_second()
    {
        var aura = Typed<StatusBlock>("sunburst-aura");
        Assert.True(aura.Refreshes && aura.Seconds == 15 && aura.TickEvery == 1, "15 s, a pulse a second, a recast starts it over");
        var area = Assert.NotNull(aura.OnTick?.Single().Inline?.Area, "the pulse is an area around the caster");
        Assert.InRange(area.Radius, 7.999, 8.001, "8 m");
        Assert.Equal(AreaAffects.Enemies, area.Affects, "enemies only");
        var damage = Assert.NotNull(area.Effects.Single().Inline?.Damage, "the burn");
        Assert.True(damage.Flat && damage.Fire == 35 && damage.Total == 35, "35 flat fire, nothing else");
        Assert.True(area.Effects.Single().Inline?.Flinch == Flinch.None, "the burns don't flinch: one every second would hold every foe near");
        var sun = Assert.NotNull(Typed<SpellBlock>("sunburst").Delivery as SelfBlock, "on the caster");
        Assert.True(sun.Effects.Single().Inline?.Applies?.Status.Name?.EndsWith("sunburst-aura") == true, "the cast puts the aura on");
        Assert.InRange(Assert.NotNull(sun.Effects.Single().Inline?.Area, "the flash").Radius, 7.999, 8.001, "the flash reaches as far as the burns");

        var signature = SupportSpells.Signatures.Single(x => x.Spell == "sunburst");
        Assert.Equal("sunburst-healing-light", signature.Perk, "Healing Light is Sunburst's signature");
        var cast = Assert.NotNull(Blocks.Find(Assert.NotNull(signature.Ability, "its ability"), Mod) as BlockHandle<AbilityBlock>, "the ability").Block;
        Assert.True((cast.Delivery as SelfBlock)?.Effects.Single().Inline?.Applies?.Status.Name?.EndsWith("sunburst-healing-light-aura") == true,
            "the ability puts Healing Light on the caster");
        var light = Typed<StatusBlock>("sunburst-healing-light-aura");
        Assert.True(light.Seconds == aura.Seconds && light.TickEvery == aura.TickEvery, "it lasts and pulses as the sunlight does");
        var heal = Assert.NotNull(light.OnTick?.Single().Inline?.Area, "an area");
        Assert.True(heal.Radius == area.Radius && heal.Affects == AreaAffects.Enemies, "one heal for each enemy in the sunlight");
        var each = Paid(heal.Effects).Single();
        Assert.True(!ReferenceEquals(each, heal.Effects.Single().Inline), "only a foe heals: a mine or a trap in the light does not");
        Assert.True(each.On == EffectOn.Caster && each.Heal == 3, "3 health to the caster");
        Assert.True(Typed<PerkBlock>("sunburst-healing-light").OnHit is null or { Count: 0 }, "nothing left on the perk's own hit");
    }

    /// <summary>Ice Storm opens with a burst (onStart, the spell's main hit), then flat ticks that slow. That the frost its look lays covers the zone,
    /// and Void Hunger's maw its own, is LookShowTests' to check: it runs offline.</summary>
    [KilnTest]
    public void Ice_Storm_opens_with_an_ice_burst_then_ticks_that_slow()
    {
        var zone = (ZoneBlock)Typed<SpellBlock>("ice-storm").Delivery;
        var burst = Assert.NotNull(zone.OnStart?.Select(r => r.Inline).FirstOrDefault(x => x?.Damage != null), "the onStart burst");
        Assert.Equal(60f, burst!.Damage!.Ice, "the burst is ice");
        Assert.True(!burst.Damage.Flat, "the burst is the main hit: scaled by the item's power");
        var tick = Assert.NotNull(zone.Effects.Select(r => r.Inline).FirstOrDefault(x => x?.Damage != null), "the tick");
        Assert.True(tick!.Damage!.Flat, "the ticks are flat");
        Assert.Equal(18f, tick.Damage.Ice, "hail after the opening burst");
        Assert.NotNull(tick.Applies, "the tick slows");
        Assert.Equal("kit-blast-frost", zone.Vfx?.Name, "the burst is seen as the zone starts");
        Assert.True(Placed("ice-storm", "ground-frost").Seconds >= zone.Seconds, "the frost lies as long as it hails");
    }

    /// <summary>A piece the look player lays for a spell (looks/show.json), which its block doesn't name.</summary>
    private static LookPart Placed(string spell, string piece) =>
        Assert.NotNull(LookData.Mine.Spells.GetValueOrDefault(spell)?.Place.FirstOrDefault(p => p.Piece == piece), $"{spell}: {piece} in its show");

    /// <summary>Void Hunger's maw is the look player's, open for as long as the zone lasts. Faerie Fire draws no dome (the game's shield dome
    /// drew as a tall bubble over everything): flowers on the ground, and its marked foes glow.</summary>
    [KilnTest]
    public void Void_Hunger_opens_its_maw_for_the_whole_zone_and_Faerie_Fire_lights_its_foes()
    {
        var hunger = (ZoneBlock)Typed<SpellBlock>("void-hunger").Delivery;
        Assert.Null(hunger.Vfx, "the zone itself shows nothing");
        var maw = Placed("void-hunger", "volume-maw");
        Assert.True(maw.Seconds == 0 && maw.For == 0, "the maw stays until the zone ends");
        Assert.Equal(hunger.Seconds, (double)LookData.Mine.Spells["void-hunger"].Seconds, "and its show knows how long that is");
        var faerie = (ZoneBlock)Typed<SpellBlock>("faerie-fire").Delivery;
        Assert.Equal("kit-ground-bloom", faerie.Vfx?.Name, "faerie-fire: flowers on open ground");
        foreach (var mark in new[] { "faerie-fire-glow", "faerie-fire-exposed" })
            Assert.NotNull(Typed<StatusBlock>(mark).Vfx, $"{mark}: the marked foe glows");
    }

    /// <summary>Disintegrate blasts out a small hole of soft ground where it stops: one dig of 1 m (never along the line, which is open air), and
    /// only through its run native, which lets it through clear of every base. Lowered to the signals Kiln acts on.</summary>
    [KilnTest]
    public void Disintegrate_digs_one_small_soft_hole_where_it_stops_and_only_clear_of_bases()
    {
        var bolt = (ProjectileBlock)Typed<SpellBlock>("disintegrate").Delivery;
        Assert.Equal(0, bolt.Pierce, "it stops at the first creature: one kill a cast at most");
        var effect = Assert.NotNull(bolt.OnImpact?.Select(r => r.Inline).FirstOrDefault(x => x?.Dig != null), "a dig where it stops");
        var dig = effect!.Dig!;
        Assert.True(!dig.Along, "one blast where it stops, not a line of them");
        Assert.Equal(DigStrength.Soft, dig.Strength, "soft ground only");
        Assert.Equal(1f, dig.Radius, "1 m");
        var run = Assert.NotNull(effect.Run, "the dig's run native, which lets it through or not");
        Assert.True((run!.FullName ?? run.Name).EndsWith("DisintegrateDig"), $"the run native is DisintegrateDig ({run.FullName ?? run.Name})");
        Assert.True(bolt.OnHit?.Any(r => r.Inline?.Run != null) == true, "the kill mark still runs on the hit");
        // what the dig became: the program of the spell says who digs and where
        var dir = Path.Combine(Path.GetTempPath(), "more-spells-damage-" + Guid.NewGuid().ToString("N"));
        try
        {
            Assert.True(Blocks.DumpPrograms(dir) > 0, "the programs were dumped");
            var listings = Directory.GetFiles(dir, "*.txt").Select(File.ReadAllText).Where(x => x.StartsWith($"{Mod} disintegrate")).ToList();
            Assert.True(listings.Count > 0, "Disintegrate has programs");
            Assert.True(listings.Any(x => x.Contains("digBy")), "a program signals the digger");
            Assert.True(listings.Any(x => x.Contains("DisintegrateDig")), "the program asks DisintegrateDig first");
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch (IOException) { }
        }
    }

    /// <summary>Disintegrate's look: no bolt to see, and where it stops the red ray drawn from its caster (the look player's, or without it
    /// 2 m pieces that meet, each turned so its up runs along the ray).</summary>
    [KilnTest]
    public void Disintegrate_is_a_red_ray_drawn_from_its_caster_to_where_it_stopped()
    {
        var bolt = (ProjectileBlock)Typed<SpellBlock>("disintegrate").Delivery;
        Assert.Null(bolt.Vfx, "the bolt itself is not seen: the ray is");
        var ray = Assert.NotNull(LookData.Mine.Spells.GetValueOrDefault("disintegrate")?.Trace.SingleOrDefault(), "one ray");
        Assert.True(ray.Line && ray.Tint == "#f2476a", $"a red line ({ray.Piece}, {ray.Tint})");
        Assert.True(bolt.OnImpact?.Any(r => r.Inline?.Run is { } run && (run.FullName ?? run.Name).EndsWith("DisintegrateRay")) == true,
            "its stop draws the ray");
        var start = new System.Numerics.Vector3(0, 1, 0);
        var end = new System.Numerics.Vector3(9, 1, 0);
        var pieces = DamageSpells.RayPieces(start, end);
        Assert.Equal(5, pieces.Count, "9 m: five pieces, none over 2 m apart");
        Assert.True(System.Numerics.Vector3.Distance(pieces[0].Mid, new System.Numerics.Vector3(0.9f, 1, 0)) < 0.01f, "the first piece's middle");
        var up = System.Numerics.Vector3.Transform(System.Numerics.Vector3.UnitY, pieces[0].Turn);
        Assert.True(System.Numerics.Vector3.Distance(up, System.Numerics.Vector3.UnitX) < 0.01f, "each piece's up runs along the ray");
        Assert.Equal(0, DamageSpells.RayPieces(start, start + new System.Numerics.Vector3(0.2f, 0, 0)).Count, "no ray under half a metre");
        Assert.Equal(DamageSpells.MaxRayPieces, DamageSpells.RayPieces(start, new System.Numerics.Vector3(500, 1, 0)).Count, "at most 30 pieces");
        var from = DamageSpells.RayStart(System.Numerics.Vector3.Zero, end);
        Assert.True(MathF.Abs(from.Y - DamageSpells.RayStartHeight) < 0.01f && from.X > 0, "it leaves at staff height, toward the target");
    }

    /// <summary>0.2.3 (a player saw Ray of Frost, Frost Shard and Chill Touch as one look, and ice on fire and lightning casts): Ray of Frost
    /// draws a ray of frost back to the staff where its bolt stops, Chill Touch's hit is a grasping hand, and only spells of cold release frost
    /// when cast.</summary>
    [KilnTest]
    public void Ray_of_Frost_Chill_Touch_and_each_schools_cast_look_are_told_apart()
    {
        var ray = (ProjectileBlock)Typed<SpellBlock>("ray-of-frost").Delivery;
        Assert.True(ray.OnImpact?.Any(r => r.Inline?.Run is { } run && (run.FullName ?? run.Name).EndsWith("FrostTrace")) == true,
            "Ray of Frost's stop draws its ray");
        Assert.Equal(NativeState.Live, Abilities.Natives.StateOf(Natives.FrostTrace.HashFor(Mod)), "FrostTrace in the server's native registry");
        var touch = (ProjectileBlock)Typed<SpellBlock>("chill-touch").Delivery;
        Assert.True(touch.OnHit?.Any(r => r.Inline?.Vfx?.Name == "kit-hit-chill") == true, "Chill Touch's hit is a chill");
        Assert.True(LookData.Mine.Spells.GetValueOrDefault("chill-touch")?.Hit.Any(p => p.Piece == "hit-grasp") == true, "and a hand that grasps");
        foreach (var (spell, look) in new[]
                 {
                     ("heat-metal", "kit-cast-ember"), ("searing-strike", "kit-cast-ember"), ("scorching-ray", "kit-cast-ember"), ("meteor-swarm", "kit-cast-ember"),
                     ("thunder-strike", "kit-cast-spark"), ("lightning-bolt", "kit-cast-spark"),
                     ("thunderclap", "kit-cast-press"), ("thunderwave", "kit-cast-press"), ("shatter", "kit-cast-press"),
                     ("blade-barrier", "kit-cast-rune"), ("shape-earth", "kit-hit-grit"), ("disintegrate", "kit-cast-veil"),
                     ("spike-growth", "kit-cast-leaf"), ("thorn-lash", "kit-cast-leaf"),
                     ("ray-of-frost", "kit-cast-frost"), ("frost-shard", "kit-cast-frost"), ("armor-of-agathys", "kit-cast-frost"),
                 })
            Assert.Equal(look, Typed<SpellBlock>(spell).Cast?.Vfx?.Name, $"{spell} releases {look}");
    }

    /// <summary>Prismatic Spray shows its fan of colours along the aim, seven beams as long as the cone reaches, and a light in the hand.</summary>
    [KilnTest]
    public void Prismatic_Spray_lays_its_fan_of_colours_out_along_the_aim()
    {
        var spell = Typed<SpellBlock>("prismatic-spray");
        var cone = (ConeBlock)spell.Delivery;
        Assert.Null(cone.Vfx, "the fan is the look player's");
        var beams = Assert.NotNull(LookData.Mine.Spells.GetValueOrDefault("prismatic-spray"), "its show").Place.Where(p => p.Piece == "beam-shaft").ToList();
        Assert.True(beams.Count == 7 && beams.Select(b => b.Tint).Distinct().Count() == 7, $"seven beams, seven colours ({beams.Count})");
        Assert.True(beams.All(b => b.Long == cone.Range), "as long as the cone reaches");
        Assert.True(beams.All(b => Math.Abs(b.Yaw) <= cone.Angle / 2), "inside its angle");
        Assert.Equal("kit-cast-dawn", Assert.NotNull(spell.Cast?.Vfx, "the hand's look").Name, "a light in the hand");
    }

    /// <summary>Heat Metal: one hit in four puts on Too Hot to Hold, whose start and end run the disarm natives.</summary>
    [KilnTest]
    public void Heat_Metal_disarms_one_hit_in_four_for_four_seconds()
    {
        var bolt = (ProjectileBlock)Typed<SpellBlock>("heat-metal").Delivery;
        var disarm = Assert.NotNull(bolt.OnHit?.Select(r => r.Inline).FirstOrDefault(x => x?.Chance is not null), "a hit with a chance");
        Assert.Equal(0.25, disarm!.Chance!.Value, "one in four");
        var status = Typed<StatusBlock>("heat-metal-disarmed");
        Assert.True(status.OnApply?.Any(r => r.Inline?.Run is { } run && (run.FullName ?? run.Name).EndsWith("HeatMetalDisarm")) == true, "its start disarms");
        Assert.True(status.OnExpire?.Any(r => r.Inline?.Run is { } run && (run.FullName ?? run.Name).EndsWith("HeatMetalRearm")) == true, "its end gives the attacks back");
    }

    /// <summary>The dig's base check: unknown bases never let it through, and a spot in a base, over or under it, or within the margin of
    /// its box, is refused; past the margin it digs.</summary>
    [KilnTest]
    public void Disintegrate_never_digs_in_or_near_a_base_or_while_the_bases_are_unknown()
    {
        var m = DamageSpells.BaseMargin;
        DamageSpells.BaseBox[] bases = [new(100, 200, 140, 240), new(-50, -50, -10, -10)];
        Assert.True(!DamageSpells.ClearOfBases(0, 0, null), "bases not read (yet): no dig");
        Assert.True(DamageSpells.ClearOfBases(0, 0, []), "no bases at all: it digs");
        Assert.True(!DamageSpells.ClearOfBases(120, 220, bases), "inside a base");
        Assert.True(!DamageSpells.ClearOfBases(-30, -30, bases), "inside the other base");
        Assert.True(!DamageSpells.ClearOfBases(100 - m + 0.5, 220, bases), "within the margin of its west side");
        Assert.True(!DamageSpells.ClearOfBases(120, 240 + m - 0.5, bases), "within the margin of its north side");
        Assert.True(DamageSpells.ClearOfBases(100 - m - 0.5, 220, bases), "past the margin");
        Assert.True(DamageSpells.ClearOfBases(200, 300, bases), "far from both");
        Assert.True(m >= 1 + 2, $"the margin ({m} m) is the 1 m blast and more");
    }

    /// <summary>What a perk pays its caster: the effects under the question whether it was a foe (src/Impacts/Foes.cs).</summary>
    private static IEnumerable<EffectBlock> Paid(IEnumerable<EffectRef>? effects) =>
        (effects ?? []).Select(r => r.Inline).OfType<EffectBlock>().SelectMany(x => x.Run?.Name == "more-spells.AFoe" && x.Then is { } then ? then.Select(t => t.Inline).OfType<EffectBlock>() : [x]);

    /// <summary>Mana a perk gives back never adds up past the spell's cost in one cast: Static Charge and Feast give it through a buff on the
    /// caster whose start pays (a refresh is no new start), and Disintegrate's Reclaimed pays at its one possible kill.</summary>
    [KilnTest]
    public void Mana_given_back_by_a_perk_stays_under_its_spells_cost()
    {
        foreach (var (perk, trigger, status, spell) in new[]
                 {
                     ("thunderclap-static-charge", "onHit", "thunderclap-static", "thunderclap"),
                     ("void-hunger-feast", "onKill", "void-hunger-fed", "void-hunger"),
                 })
        {
            var p = Typed<PerkBlock>(perk);
            var effects = Paid(trigger == "onHit" ? p.OnHit : p.OnKill).ToList();
            Assert.Equal(1, effects.Count, $"{perk}: one effect");
            var e = effects[0]!;
            Assert.Equal(EffectOn.Caster, e.On, $"{perk}: on the caster");
            Assert.True(e.Restores == null, $"{perk}: gives no mana straight from the hit, which would pay once per enemy");
            Assert.True(e.Applies?.Status.Name?.EndsWith(status) == true, $"{perk}: puts {status} on the caster");
            var s = Typed<StatusBlock>(status);
            Assert.True(s.Refreshes, $"{status}: applied again it refreshes, no new start and no more mana");
            var mana = s.OnApply?.Select(r => r.Inline?.Restores?.Mana ?? 0).Sum() ?? 0;
            var cost = Spells.Single(x => x.Name == spell).Mana;
            Assert.True(mana > 0 && mana < cost, $"{status}: gives {mana} mana once, under {spell}'s {cost}");
            Assert.True(s.OnTick == null && s.OnExpire == null, $"{status}: gives nothing more while it lasts or as it ends");
        }
        var reclaimed = Paid(Typed<PerkBlock>("disintegrate-reclaimed").OnKill).Sum(x => x.Restores?.Mana ?? 0);
        Assert.True(reclaimed > 0 && reclaimed < Spells.Single(x => x.Name == "disintegrate").Mana, $"Reclaimed gives {reclaimed}, under Disintegrate's cost (one kill a cast)");
    }

    /// <summary>No perk can set itself or another off: what the perks and the thaw do is effects' hits (never a trigger's), and none of them
    /// applies a freeze or a stun that could start another thaw.</summary>
    [KilnTest]
    public void The_signature_perks_and_the_thaw_apply_no_freeze_or_stun()
    {
        string[] stuns = ["cone-of-cold-freeze", "cone-of-cold-deep-freeze", "ice-storm-frozen", "thunderwave-stun", "sunburst-stun"];
        static IEnumerable<EffectBlock> Area(IEnumerable<EffectRef>? effects) =>
            (effects ?? []).Select(r => r.Inline).Where(x => x?.Area != null).SelectMany(x => x!.Area!.Effects.Select(r => r.Inline)).OfType<EffectBlock>();
        var thaw = Area(Typed<StatusBlock>("cone-of-cold-deep-freeze").OnExpire).ToList();
        Assert.True(thaw.Count > 0, "the thaw is an area");
        Assert.True(thaw.All(x => x.Applies == null && x.Damage?.Flat == true), "the thaw's burst is flat damage and applies nothing");
        foreach (var e in Eternals)
        {
            var p = Typed<PerkBlock>(e.Signature);
            foreach (var x in Area(p.OnHit).Concat(Area(p.OnKill)).Concat(Area(p.OnHitTaken)))
                Assert.True(x.Applies == null || !stuns.Any(s => x.Applies.Status.Name?.EndsWith(s) == true), $"{e.Signature}: its area stuns nothing");
        }
    }

    /// <summary>A negative resist is more damage taken (Kiln's docs), but how much depends on the creature's own resistance: the text of the
    /// marks says "more", never a number.</summary>
    [KilnTest]
    public void The_marks_that_lower_resistance_promise_no_number()
    {
        foreach (var status in new[] { "faerie-fire-glow", "faerie-fire-exposed", "ray-of-frost-brittle", "shatter-cracked" })
            Assert.True(!(Typed<StatusBlock>(status).Description ?? "").Contains('%'), $"{status}: no percentage in its text");
        foreach (var perk in new[] { "faerie-fire-exposed-mark", "ray-of-frost-deep-freeze", "shatter-crack" })
        {
            var p = Typed<PerkBlock>(perk);
            Assert.True(!(p.Description ?? "").Contains('%') && !(p.Value ?? "").Contains('%'), $"{perk}: no percentage in its text or value");
        }
    }

    /// <summary>Prismatic Spray's roll, run as its block runs it: the whole magical hit lands on one element, nothing is lost or added, and
    /// exactly the check of that element lets its status through.</summary>
    [KilnTest]
    public void Prismatic_Spray_moves_the_whole_hit_onto_one_element_and_only_its_status_follows()
    {
        var target = new EntityId(0x7fff_fff0u);
        var seen = new HashSet<int>();
        for (var i = 0; i < 200; i++)
        {
            var instance = 0x7fff_0000u + (uint)i;   // a program instance of the test's own: the natives key their pick by it
            var damage = new DamageSetup(4, 0, 0, 170, 0, 0, 0, 0, 0, 0, 0, 0, 0);
            Assert.True(PrismaticSpray.RollFor(instance, target, ref damage), "the roll lets the hit through");
            float[] elements = [damage.Fire, damage.Ice, damage.Lightning, damage.Poison, damage.Fog];
            Assert.Equal(1, elements.Count(x => x != 0), $"one element of [{string.Join(", ", elements)}]");
            Assert.InRange(elements.Sum(), 169.999, 170.001, "the hit's total");
            Assert.Equal(4.0, (double)damage.Cut, "a physical share stays as it was");
            var pick = Array.FindIndex(elements, x => x != 0);
            seen.Add(pick);
            Assert.Equal(pick, PrismaticSpray.PickOf(instance, target), "the status checks read the element the roll moved the hit onto");
            Assert.Equal(-1, PrismaticSpray.PickOf(instance, new EntityId(0x7fff_ffefu)), "another target of the same cast has no pick yet");
        }
        Assert.Equal(PrismaticSpray.Elements, seen.Count, "200 rolls reach all five elements");
    }

    /// <summary>Disintegrate's dust: only a death of the creature it struck, by its caster and right after the hit, is its kill, and only once.</summary>
    [KilnTest]
    public void A_Disintegrate_kill_is_its_casters_kill_of_what_it_struck_once()
    {
        EntityId target = new(0x7fff_fff1u), caster = new(0x7fff_fff2u), other = new(0x7fff_fff3u);
        Assert.True(DamageSpells.DisintegrateMark(target, caster), "the mark lets the hit through");
        Assert.True(!DamageSpells.TakeKill(target, other), "a kill by someone else is not Disintegrate's");
        Assert.True(DamageSpells.DisintegrateMark(target, caster), "marked again");
        Assert.True(DamageSpells.TakeKill(target, caster), "the caster's kill right after the hit is Disintegrate's");
        Assert.True(!DamageSpells.TakeKill(target, caster), "and only once");
        Assert.True(!DamageSpells.TakeKill(other, caster), "nothing it did not strike");
    }

    // The one live check needs the Spawn service, which MoreSpells.csproj does not list yet. To switch it on: add Spawn to
    // <KilnServices> and <DefineConstants>$(DefineConstants);LIVE_TESTS</DefineConstants> to the csproj.
#if LIVE_TESTS
    /// <summary>The one live check: Faerie Fire's status on a creature (the design leans on a status changing an NPC's
    /// resistances, which only the game can say). A creature is spawned, given the buff, and has it a few steps later.</summary>
    [KilnTest(TimeoutSeconds = 40)]
    public async Task Faerie_Fire_puts_its_status_on_a_creature(TestContext t)
    {
        var block = Assert.NotNull(Blocks.Find("faerie-fire-glow", Mod), "the status block");
        var creature = await Spawn.Entity("Enemy_Scavenger_Melee03", new WorldPosition(3865.8, 833.0, 1433.8), 0, new SpawnOptions { Tag = "more-spells-test", Flags = SpawnFlags.Transient });
        try
        {
            await t.Ticks(5);
            Assert.True(Spawn.Exists(creature), "the creature is in the world");
            await Abilities.ApplyBuff(creature, block.Guid, null, EntityId.None);
            await t.Ticks(10);
            var id = Abilities.IdOf(block.Guid);
            Assert.True(Abilities.BuffsOf(creature).Any(b => b.Id == id), "the creature has the Faerie Fire status");
        }
        finally
        {
            Spawn.Destroy(creature);
        }
    }
#endif
}
