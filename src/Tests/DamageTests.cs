// SPDX-License-Identifier: MIT
// Lab tests of the damage lane (evocation + necromancy): `kiln test more-spells`. They read back what the blocks became in the
// running game's data: the item, its level, mana and power, the damage kind, the recipe at the Alchemist, the statuses. They
// cannot see anything drawn or done by an effect. Two run the lane's C# directly: Prismatic Spray's roll and Disintegrate's kill mark.
// One live check, off unless LIVE_TESTS is defined, puts Faerie Fire's status on a creature.
using System;
using System.Collections.Generic;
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
        new("ray-of-frost", 6, 36, 30, "magicalIceDamage", ("Material_T1_Salt", 2), ("Material_T1_Resin", 2), ("Material_T1_MushroomDrop_ShroudLiquid", 1)),
        new("thunderclap", 12, 58, 45, "magicalLightningDamage", ("Material_T2_Amber", 2), ("Material_T2_Glow_Dust", 2), ("Material_T2_CorruptedBoarTusk", 1)),
        new("burning-hands", 13, 62, 52, "magicalFireDamage", ("Material_T2_Amber", 2), ("Material_T2_Glow_Dust", 1), ("Material_T2_CorruptedBoarTusk", 2)),
        new("thunderwave", 14, 78, 52, "magicalLightningDamage", ("Material_T2_Amber", 3), ("Material_T2_Glow_Dust", 2), ("Material_T2_CorruptedBoarTusk", 2)),
        new("frost-shard", 12, 66, 48, "magicalIceDamage", ("Material_T2_Amber", 2), ("Material_T2_CorruptedBoarTusk", 1), ("Material_T1_Salt", 3)),
        new("faerie-fire", 14, 70, null, null, ("Material_T2_Glow_Dust", 3), ("Material_T2_Amber", 1), ("Material_T2_CorruptedBoarTusk", 1)),
        new("shatter", 16, 85, 85, "magicalLightningDamage", ("Material_T3_Bronze_Bar", 1), ("Material_T3_Fossilized_Bone_Dust", 2), ("Material_T3_Ammoniak_Gland", 2)),
        new("lightning-bolt", 22, 105, 95, "magicalLightningDamage", ("Material_T4_Lapislazuli", 2), ("Material_T4_Nitrate", 2), ("Material_T4_Sulfur", 1)),
        new("ice-storm", 24, 125, null, null, ("Material_T4_Lapislazuli", 2), ("Material_T4_FellMist", 1), ("Material_T4_Nitrate", 1)),
        new("cone-of-cold", 29, 150, 115, "magicalIceDamage", ("Material_T5_Amethyst", 2), ("Material_T5_Obsidian", 1), ("Material_T5_ChitinPowder", 2), ("Material_T3_ShroudAdhesive", 1)),
        // the hit starts as fire and PrismaticRoll moves it onto a random element when the spell runs
        new("prismatic-spray", 37, 190, 170, "magicalFireDamage", ("Material_T6_Gold_Bar", 1), ("Material_T6_Green_Vitriol_Dust", 2), ("Material_T6_Aquamarine_Dust", 2)),
        new("sunburst", 46, 280, 140, "magicalFireDamage", ("Material_T7_Moonstone", 2), ("Material_T7_Diamond_Dust", 2), ("Material_T7_LavaPlant_Magma_Gel", 2), ("Material_T7_Celesthium_Bar", 1)),
        // necromancy
        new("chill-touch", 8, 34, 32, "magicalFogDamage", ("Material_T1_MushroomDrop_ShroudLiquid", 2), ("Material_T1_Bonemeal", 2), ("Material_T1_Salt", 1)),
        new("heat-metal", 16, 72, 25, "magicalFireDamage", ("Material_T3_Bronze_Bar", 1), ("Material_T3_Ammoniak_Gland", 2), ("Material_T3_Fossilized_Bone_Dust", 1)),
        new("void-hunger", 30, 155, null, null, ("Material_T5_Amethyst", 2), ("Material_T5_Obsidian", 2), ("Material_T3_ShroudAdhesive", 2), ("Material_T5_ChitinPowder", 1)),
        new("disintegrate", 38, 215, 260, "magicalFogDamage", ("Material_T6_Gold_Bar", 1), ("Material_T6_Green_Vitriol_Dust", 3), ("Material_T6_Aquamarine_Dust", 1)),
        new("circle-of-death", 47, 290, 170, "magicalFogDamage", ("Material_T7_Moonstone", 2), ("Material_T7_Diamond_Dust", 3), ("Material_T7_Celesthium_Bar", 2)),
    ];

    /// <summary>The statuses the lane owns and how long each lasts (the game's own buffs are checked by the block's load).</summary>
    private static readonly (string Name, double Seconds)[] Statuses =
    [
        ("faerie-fire-glow", 2.5),
        ("prismatic-spray-shock", 3), ("prismatic-spray-venom", 6), ("prismatic-spray-withering", 6),
        ("heat-metal-scorch", 10), ("void-hunger-drag", 2),
    ];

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

    /// <summary>Prismatic Spray's roll, run as its block runs it: the whole magical hit lands on one element, nothing is lost or added, and
    /// exactly the check of that element lets its status through.</summary>
    [KilnTest]
    public void Prismatic_Spray_moves_the_whole_hit_onto_one_element_and_only_its_status_follows()
    {
        var target = new EntityId(0x7fff_fff0u);
        var seen = new HashSet<int>();
        for (var i = 0; i < 200; i++)
        {
            var damage = new DamageSetup(4, 0, 0, 170, 0, 0, 0, 0, 0, 0, 0, 0, 0);
            Assert.True(PrismaticSpray.Roll(default, target, ref damage), "the roll lets the hit through");
            float[] elements = [damage.Fire, damage.Ice, damage.Lightning, damage.Poison, damage.Fog];
            Assert.Equal(1, elements.Count(x => x != 0), $"one element of [{string.Join(", ", elements)}]");
            Assert.InRange(elements.Sum(), 169.999, 170.001, "the hit's total");
            Assert.Equal(4.0, (double)damage.Cut, "a physical share stays as it was");
            var pick = Array.FindIndex(elements, x => x != 0);
            seen.Add(pick);
            bool[] checks =
            [
                PrismaticSpray.IsFire(default, target), PrismaticSpray.IsIce(default, target), PrismaticSpray.IsLightning(default, target),
                PrismaticSpray.IsPoison(default, target), PrismaticSpray.IsShroud(default, target),
            ];
            Assert.Equal(1, checks.Count(c => c), "one status check passes");
            Assert.True(checks[pick], $"the check that passes is the element's ({pick})");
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
