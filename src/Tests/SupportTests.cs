// SPDX-License-Identifier: MIT
// In-server tests for the abjuration, healing and martial spells: `kiln test more-spells`. They read back what the blocks became in the
// running game's data (items, recipes, buffs). What a spell does when cast needs a player; the two live checks here use one if there is
// one, and skip if not.
using Kiln;
using Kiln.Testing;
using Assert = Kiln.Testing.Assert;

// These tests read the game's data through Kiln.Content, which MoreSpells.csproj does not list in <KilnServices> yet: add "Content" there
// (the lanes' report asks for it), then delete this line.
#pragma warning disable KILN108

namespace MoreSpells;

public sealed class SupportTests
{
    private const string Mod = "more-spells";
    private const long Alchemist = 0xc86873f9;
    private static string G(string block) => $"{Mod}.{block}";

    /// <summary>One spell as designed: its level, mana, and what the Alchemist asks for. None of these spells deals a first hit of its own,
    /// so there is no damage field to read back; their numbers are in the statuses and effects. The numbers are the first pass of the
    /// blocks; change them together.</summary>
    private sealed record Spell(string Name, int Level, int Mana, (string Item, int Count)[] Needs);

    private static readonly Spell[] Spells =
    [
        // abjuration
        new("mage-armor", 8, 20, [("Material_T1_Resin", 6), ("Material_T1_Bonemeal", 3), ("Material_T1_Salt", 2)]),
        new("elemental-ward", 13, 30, [("Material_T2_Amber", 4), ("Material_T2_Glow_Dust", 1), ("Material_T2_CorruptedBoarTusk", 1)]),
        new("lesser-restoration", 16, 35, [("Material_T3_Fossilized_Bone_Dust", 3), ("Material_T3_Bronze_Bar", 1), ("Material_T3_Ammoniak_Gland", 1)]),
        new("spirit-guardians", 29, 80, [("Material_T5_Amethyst", 3), ("Material_T5_ChitinPowder", 2), ("Material_T3_ShroudAdhesive", 10)]),
        new("greater-invisibility", 37, 90, [("Material_T6_Gold_Bar", 1), ("Material_T6_Aquamarine_Dust", 2), ("Material_T6_Green_Vitriol_Dust", 1)]),
        // healing
        new("healing-word", 13, 30, [("Material_T1_Bonemeal", 3), ("Material_T2_Amber", 2), ("Material_T2_Glow_Dust", 1)]),
        new("bless", 14, 35, [("Material_T2_Amber", 3), ("Material_T2_Glow_Dust", 1), ("Material_T2_CorruptedBoarTusk", 1)]),
        new("healing-grove", 23, 55, [("Material_T4_Lapislazuli", 4), ("Material_T4_Nitrate", 3), ("Material_T4_FellMist", 1)]),
        new("mass-healing-word", 29, 75, [("Material_T5_Amethyst", 2), ("Material_T5_ChitinPowder", 2), ("Material_T3_ShroudAdhesive", 6)]),
        new("mass-cure-wounds", 37, 95, [("Material_T6_Gold_Bar", 1), ("Material_T6_Green_Vitriol_Dust", 1), ("Material_T6_Aquamarine_Dust", 2)]),
        // martial
        new("hunters-mark", 14, 25, [("Material_T2_Amber", 2), ("Material_T2_CorruptedBoarTusk", 2), ("Material_T2_Glow_Dust", 1)]),
        new("searing-strike", 16, 30, [("Material_T3_Bronze_Bar", 1), ("Material_T3_Fossilized_Bone_Dust", 2), ("Material_T3_Ammoniak_Gland", 1)]),
        new("thunder-strike", 17, 30, [("Material_T3_Bronze_Bar", 1), ("Material_T3_Fossilized_Bone_Dust", 2), ("Material_T3_Ammoniak_Gland", 1)]),
    ];

    /// <summary>The statuses the spells own (each is a game buff), by block name.</summary>
    private static readonly string[] Statuses =
    [
        "mage-armor-ward", "elemental-ward-resist", "greater-invisibility-veil", "spirit-guardians-aura", "spirit-guardians-slow",
        "bless-blessing",
        "hunters-mark-mark", "searing-strike-ready", "searing-strike-burn", "thunder-strike-ready", "thunder-strike-shock",
    ];

    [KilnTest]
    public void Blocks_loaded_with_no_errors()
    {
        var report = Blocks.Report().GetValueOrDefault(Mod);
        Assert.NotNull(report.Blocks, "the mod has blocks");
        Assert.True(report.Errors is { Count: 0 }, $"block errors: [{string.Join(" | ", report.Errors ?? [])}]");
        foreach (var spell in Spells) Assert.NotNull(Blocks.Find(spell.Name, Mod), $"block {spell.Name}");
        foreach (var name in Statuses) Assert.NotNull(Blocks.Find(name, Mod), $"block {name}");
    }

    [KilnTest]
    public void Every_spell_is_an_item_of_its_level_with_its_mana_cost()
    {
        foreach (var spell in Spells)
        {
            Assert.NotNull(Content.Items.Get(G(spell.Name)), $"{spell.Name}: the item");
            var data = Assert.NotNull(Content.ItemData.Get(G(spell.Name)), $"{spell.Name}: the item's data");
            Assert.Equal((double)spell.Level, data.Get("itemLevelRange.minLevel").Number, $"{spell.Name}: level");
            Assert.Equal((double)spell.Level, data.Get("itemLevelRange.maxLevel").Number, $"{spell.Name}: one level");
            // the tooltip's first row is the mana cost (the lowering puts it first, then the charge time)
            Assert.Equal((double)spell.Mana, data.Get("uiValues[0].value").Number, $"{spell.Name}: mana");
        }
    }

    [KilnTest]
    public void Every_spell_is_made_at_the_Alchemist_twenty_at_a_time_from_what_its_tier_asks()
    {
        foreach (var spell in Spells)
        {
            var recipe = Assert.NotNull(Content.Recipes.Get(G(spell.Name) + ".recipe"), $"{spell.Name}: the registered recipe");
            Assert.Equal(Alchemist, recipe.Get("workshopId").Integer, $"{spell.Name}: crafted at the Alchemist");
            Assert.Equal(spell.Needs.Length, recipe.Inputs.Count, $"{spell.Name}: number of ingredients");
            foreach (var (item, count) in spell.Needs)
                Assert.True(recipe.Inputs.Contains(RecipeStack.Of(item, count)), $"{spell.Name}: {count} x {item}");
            Assert.Equal(1, recipe.Outputs.Count, $"{spell.Name}: one product");
            Assert.Equal(RecipeStack.Of(G(spell.Name), 20), recipe.Outputs[0], $"{spell.Name}: twenty charges");
        }
    }

    /// <summary>The C# finds a status on an entity by comparing <c>EntityBuff.Id</c> with <c>Blocks.Find(...).Id</c>: that only works while
    /// the game's buff has the id of the block's GUID, which this checks.</summary>
    [KilnTest]
    public void Every_status_is_a_buff_of_the_game_with_its_blocks_id_and_every_spell_and_status_was_lowered()
    {
        foreach (var name in Statuses)
        {
            var block = Assert.NotNull(Blocks.Find(name, Mod), $"{name}: the block");
            var buff = Assert.NotNull(Content.Buffs.Get(block.GameName), $"{name}: the game's buff ({block.GameName})");
            Assert.Equal(block.Id, buff.Id, $"{name}: the buff's id is the block's");
            Assert.NotNull(Blocks.Lowered(name, Mod), $"{name}: what the status became");
        }
        foreach (var spell in Spells) Assert.NotNull(Blocks.Lowered(spell.Name, Mod), $"{spell.Name}: what the block became");
    }

    /// <summary>The mark's time in the C# must be the status's seconds.</summary>
    [KilnTest]
    public void Hunters_mark_lasts_as_long_as_the_code_remembers_it()
    {
        var block = Assert.NotNull(Blocks.Find("hunters-mark-mark", Mod), "the mark's block");
        var buff = Assert.NotNull(Content.Buffs.Get(block.GameName), "the mark's buff");
        Assert.Equal((double)SupportSpells.MarkSeconds, buff.Get("defaultLifeTime").Number, "the mark's seconds");
    }

    /// <summary>What a Strike takes: a melee weapon, a shield or an arrow, never a staff, a wand or a spell's charge.</summary>
    [KilnTest]
    public void A_strike_takes_weapons_shields_and_arrows_and_not_magic()
    {
        foreach (var name in new[] { "Weapon_T3_1H_Sword_01", "Weapon_T4_2H_Daggers_DPS", "Weapon_T2_2H_Bow_01", "Shield_T3_Tank",
                     "Ammo_T3_Arrow_Bronze_lvl17", "Ammo_T2_Arrow_Magic_Ice_Eternal_lvl10" })
            Assert.True(SupportSpells.IsWeaponOrArrowName(name), $"{name} strikes");
        foreach (var name in new[] { "Weapon_T4_2H_Staff_02", "Weapon_T3_1H_Wand_01_Fire", "Ammo_T4_Spell_Fire_Bolt_lvl22",
                     "Ammo_T1_Spell_Ice_Bolt_lvl5", "more-spells.searing-strike", "Tool_T2_Pickaxe", "", null })
            Assert.True(!SupportSpells.IsWeaponOrArrowName(name), $"{name ?? "null"} does not strike");
    }

    /// <summary>The live check, with a player in the game (skipped with nobody): Mage Armor's ward and Greater Invisibility's veil go on as
    /// buffs and are listed on them; the veil's native shelters the player (this needs <c>SupportSpells.Register(this)</c> in OnLoad), and
    /// taking the veil off early lets go of them.</summary>
    [KilnTest(TimeoutSeconds = 30)]
    public async Task Mage_armor_and_the_invisibility_veil_go_on_a_player_and_the_veil_shelters_them(TestContext t)
    {
        var player = Players.All.FirstOrDefault();
        if (player == null) { Assert.Skip("no player in the game"); return; }
        var ward = Assert.NotNull(Blocks.Find("mage-armor-ward", Mod), "the ward's block");
        var veil = Assert.NotNull(Blocks.Find("greater-invisibility-veil", Mod), "the veil's block");
        // the shelter part only where this server has it and nothing else holds the player already
        var watchShelter = Capabilities.Is("combat.shelter") && !Combat.IsSheltered(player.Entity);
        bool wardOff, veilOff;
        try
        {
            await Abilities.ApplyBuff(player.Entity, ward.Guid, TimeSpan.FromSeconds(5), player.Entity);
            await Abilities.ApplyBuff(player.Entity, veil.Guid, TimeSpan.FromSeconds(5), player.Entity);
            await t.Ticks(5);
            var buffs = Abilities.BuffsOf(player.Entity);
            Assert.True(buffs.Any(b => b.Id == ward.Id), "Mage Armor's ward is among the player's buffs");
            Assert.True(buffs.Any(b => b.Id == veil.Id), "the veil is among the player's buffs");
            if (watchShelter) Assert.True(Combat.IsSheltered(player.Entity), "the veil's native sheltered the player");
        }
        finally
        {
            wardOff = (await Abilities.RemoveBuff(player.Entity, ward.Guid)).Ok;
            veilOff = (await Abilities.RemoveBuff(player.Entity, veil.Guid)).Ok;
        }
        Assert.True(wardOff, "the ward comes off");
        Assert.True(veilOff, "the veil comes off");
        await t.Ticks(5);
        if (watchShelter) Assert.True(!Combat.IsSheltered(player.Entity), "taking the veil off let go of the player");
    }
}
