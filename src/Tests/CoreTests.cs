// SPDX-License-Identifier: MIT
// Lab tests of the core spells: `kiln test more-spells`. They read back what content/core.json and blocks/core.json became in the running
// game's data: each copy of a game spell with its base, level, mana, power and damage kind; each Eternal's rarity, stack and five perks;
// the recipes at the Alchemist; Blink's two spells; no Shroud time on any copy. Some run the C# directly: which hits Drain Life heals from
// and how much, the leftover dropped on leave, and Blink's reach. They cannot see a beam, a cast or a teleport.
using System;
using System.Linq;
using Kiln;
using Kiln.Testing;
using Assert = Kiln.Testing.Assert;

namespace MoreSpells;

public sealed class CoreTests
{
    private const string Mod = "more-spells";
    private const long Alchemist = 0xc86873f9L;
    private static string G(string name) => $"{Mod}.{name}";

    // The game's perks the Eternals take, by GUID (the local catalog's).
    private static readonly Guid ManaCost5 = Guid.Parse("2434a4d7-14da-405c-a3e6-791851936acc");
    private static readonly Guid ManaCost10 = Guid.Parse("1e65847e-bbf4-44ac-958c-2a68057e0702");
    private static readonly Guid MagicCrit5 = Guid.Parse("77cfe923-05e0-43c0-b76e-a615ee9853ba");
    private static readonly Guid ChargeTime10 = Guid.Parse("db477c9e-d600-4b05-a0bc-7aa0855a9ed2");
    private static readonly Guid Fire10 = Guid.Parse("53095b4b-f5c3-48f3-93cd-fb795a65c8c2");
    private static readonly Guid Ice10 = Guid.Parse("1b55ed88-2a4d-470f-b099-0df9dd095381");
    private static readonly Guid Shroud10 = Guid.Parse("bb1f79e0-4422-4003-b718-ad5a8e312497");

    /// <param name="Name">The item's name after the mod's (content/core.json).</param>
    /// <param name="Guid">Its GUID.</param>
    /// <param name="Level">Its one level.</param>
    /// <param name="Mana">Its mana cost.</param>
    /// <param name="Power">The tooltip's damage at its level.</param>
    /// <param name="Kind">The game's damage field that holds the whole hit.</param>
    /// <param name="Perks">An Eternal's five perks, game GUIDs and, last, its signature perk block; empty for an ammo spell.</param>
    private sealed record Copy(string Name, string Guid, int Level, int Mana, int Power, string Kind, object[] Perks)
    {
        public bool Eternal => Perks.Length > 0;
    }

    private static readonly Copy[] Copies =
    [
        new("fire-breath", "1a149d95-e939-52d9-819b-86257c3441c5", 30, 42, 54, "magicalFireDamage", []),
        new("fire-breath-eternal", "b08fc089-f259-514e-8fea-0cf041831041", 45, 62, 81, "magicalFireDamage",
            [ManaCost5, MagicCrit5, ManaCost5, Fire10, "fire-breath-wildfire"]),
        new("ice-beam", "fede6897-f312-5cc8-8b01-7c690e1e4637", 30, 42, 52, "magicalIceDamage", []),
        new("ice-beam-eternal", "f66f337f-69e2-57c5-9021-46d29912b42f", 45, 62, 78, "magicalIceDamage",
            [ManaCost5, MagicCrit5, ManaCost5, Ice10, "ice-beam-shatter"]),
        new("meteor", "ee471fe8-a3fe-5671-9a45-57a3f2d9e710", 27, 182, 190, "magicalFireDamage", []),
        new("meteor-eternal", "e4787300-c403-5569-b998-e0b9aadcc0fa", 45, 389, 285, "magicalFireDamage",
            [ChargeTime10, ManaCost10, ChargeTime10, Fire10, "meteor-aftershock"]),
        new("drain-life", "e88cbc8c-edc4-55b7-9885-ab2b32f7b50b", 24, 36, 42, "magicalFogDamage", []),
        new("drain-life-eternal", "5e4d7518-c7bf-5952-b048-91392b7eb9d1", 38, 52, 63, "magicalFogDamage",
            [ManaCost5, MagicCrit5, ManaCost5, Shroud10, "drain-life-soul-harvest"]),
    ];

    /// <summary>What each recipe takes besides (for an Eternal) the 20 ammo spells, and how many it makes.</summary>
    private static readonly (string Name, int Makes, (string Item, int Count)[] Needs)[] Recipes =
    [
        ("fire-breath", 20, [("Material_T5_Amethyst", 1), ("Material_T5_Obsidian", 2), ("Material_T5_ChitinPowder", 1), ("Material_T4_Sulfur", 4)]),
        ("fire-breath-eternal", 1, [(G("fire-breath"), 20), ("Material_T7_LavaPlant_Magma_Gel", 10), ("Material_T7_Diamond_Dust", 5), ("Material_T7_Sparkling_Dust", 3)]),
        ("ice-beam", 20, [("Material_T5_Amethyst", 1), ("Material_T5_Obsidian", 1), ("Material_T5_ChitinPowder", 1), ("Material_T1_Salt", 6)]),
        ("ice-beam-eternal", 1, [(G("ice-beam"), 20), ("Material_T7_Moonstone", 6), ("Material_T7_Diamond_Dust", 5), ("Material_T7_Sparkling_Dust", 3)]),
        ("meteor", 20, [("Material_T4_Sulfur", 4), ("Material_T4_Nitrate", 3), ("Material_T4_FellMist", 1), ("Material_T1_Coal_Powder", 8)]),
        ("meteor-eternal", 1, [(G("meteor"), 20), ("Material_T7_LavaPlant_Magma_Gel", 10), ("Material_T7_Celesthium_Bar", 2), ("Material_T7_Sparkling_Dust", 3)]),
        ("drain-life", 20, [("Material_T4_Lapislazuli", 2), ("Material_T4_FellMist", 1), ("Material_T3_CorrosiveBlood", 3)]),
        ("drain-life-eternal", 1, [(G("drain-life"), 20), ("Material_T6_LizardBlood", 6), ("Material_T6_Aquamarine_Dust", 4), ("Material_T6_ShroudHeart02", 2)]),
        ("blink", 20, [("Material_T3_Bronze_Bar", 1), ("Material_T3_Fossilized_Bone_Dust", 2), ("Material_T3_Ammoniak_Gland", 2)]),
        ("blink-eternal", 1, [(G("blink"), 20), ("Material_T6_Aquamarine_Dust", 4), ("Material_T6_Gold_Bar", 2), ("Material_T6_Fog_Essence03_ShroudRelic", 2)]),
    ];

    private static readonly string[] SignaturePerks = ["fire-breath-wildfire", "ice-beam-shatter", "meteor-aftershock", "drain-life-soul-harvest"];

    [KilnTest]
    public void The_core_blocks_loaded_with_no_errors()
    {
        var report = Blocks.Report().GetValueOrDefault(Mod);
        Assert.True(report.Errors is { Count: 0 }, $"block errors: [{string.Join(" | ", report.Errors ?? [])}]");
        foreach (var name in SignaturePerks.Append("blink").Append("blink-eternal")) Assert.NotNull(Blocks.Find(name, Mod), $"block {name}");
    }

    [KilnTest]
    public void Every_copy_is_an_item_of_its_own_with_its_GUID()
    {
        foreach (var copy in Copies)
        {
            var item = Assert.NotNull(Content.Items.Get(G(copy.Name)), $"{copy.Name}: the item");
            Assert.Equal(Guid.Parse(copy.Guid), item.Guid, $"{copy.Name}: GUID");
            Assert.Equal(NewContent.IdOf(item.Guid), (uint)item.Id, $"{copy.Name}: id");
        }
    }

    [KilnTest]
    public void Every_copy_has_the_level_mana_power_and_damage_kind_of_its_design()
    {
        foreach (var copy in Copies)
        {
            var data = Assert.NotNull(Content.ItemData.Get(G(copy.Name)), $"{copy.Name}: the item's data");
            Assert.Equal((double)copy.Level, data.Get("itemLevelRange.minLevel").Number, $"{copy.Name}: level");
            Assert.Equal((double)copy.Level, data.Get("itemLevelRange.maxLevel").Number, $"{copy.Name}: one level");
            Assert.Equal((double)copy.Mana, data.Get("impactValues.ManaCost").Number, $"{copy.Name}: mana");
            // the game's damage formula, as Kiln solves it (docs/kiln/modding/item-blocks.md, "What is derived")
            var made = (int)((float)(int)(10 * 0.15f * copy.Level + 10) * (float)data.Get("damageSetup.dmgMod").Number * (float)data.Get("damageSetup.speedMod").Number);
            Assert.InRange(made, copy.Power - 1, copy.Power + 1, $"{copy.Name}: power");
            Assert.InRange(data.Get("damageSetup.distribution." + copy.Kind).Number, 0.999, 1.001, $"{copy.Name}: {copy.Kind}");
            if (copy.Kind != "magicalFogDamage")
                Assert.Equal(0.0, data.Get("damageSetup.distribution.magicalFogDamage").Number, $"{copy.Name}: no shroud damage left");
        }
    }

    /// <summary>The game's Shroud Beam and Shroud Meteor cost 240 s of time in the Shroud (config 0xbc3567e0); none of these copies does.</summary>
    [KilnTest]
    public void No_copy_costs_time_in_the_Shroud()
    {
        foreach (var copy in Copies)
        {
            var data = Assert.NotNull(Content.ItemData.Get(G(copy.Name)), $"{copy.Name}: the item's data");
            Assert.Equal(0.0, data.Get("impactValues.0xbc3567e0").Number, $"{copy.Name}: time in the Shroud");
        }
    }

    [KilnTest]
    public void Every_Eternal_is_one_Legendary_item_with_four_stat_perks_and_its_signature_perk_last()
    {
        foreach (var copy in Copies)
        {
            var data = Assert.NotNull(Content.ItemData.Get(G(copy.Name)), $"{copy.Name}: the item's data");
            if (!copy.Eternal)
            {
                Assert.True(data.Get("maxStackSize").Number > 1, $"{copy.Name}: an ammo spell stacks");
                continue;
            }
            Assert.Equal(1.0, data.Get("maxStackSize").Number, $"{copy.Name}: one per stack");
            Assert.Equal("Legendary", data.Get("rarity").Name, $"{copy.Name}: rarity");
            Assert.True((data.Get("flags").Name ?? "").Contains("HasPIDE"), $"{copy.Name}: an item entity of its own, as the game's Eternals ({data.Get("flags").Name})");
            for (var i = 0; i < 5; i++)
            {
                var want = copy.Perks[i] is Guid g ? g : Assert.NotNull(Blocks.Find((string)copy.Perks[i], Mod), $"{copy.Name}: perk block {copy.Perks[i]}").Guid;
                Assert.Equal(want, data.Get($"perkReferences[{i}]").Guid, $"{copy.Name}: perk {i}");
            }
        }
    }

    [KilnTest]
    public void Every_recipe_is_at_the_Alchemist_and_an_Eternal_takes_twenty_of_its_ammo_spell()
    {
        foreach (var (name, makes, needs) in Recipes)
        {
            var recipe = Assert.NotNull(Content.Recipes.Get(G(name) + ".recipe"), $"{name}: the recipe");
            Assert.Equal(Alchemist, recipe.Get("workshopId").Integer, $"{name}: the Alchemist");
            Assert.Equal(needs.Length, recipe.Inputs.Count, $"{name}: how many ingredients");
            foreach (var (item, count) in needs)
                Assert.True(recipe.Inputs.Contains(RecipeStack.Of(item, count)), $"{name}: {count} of {item}");
            Assert.Equal(1, recipe.Outputs.Count, $"{name}: one output");
            Assert.Equal(RecipeStack.Of(G(name), makes), recipe.Outputs[0], $"{name}: makes {makes}");
        }
    }

    [KilnTest]
    public void Blink_and_Eternal_Blink_are_spells_of_their_level_and_mana_and_Eternal_Blink_is_never_used_up()
    {
        foreach (var (name, level, mana) in new[] { ("blink", 16, 50), ("blink-eternal", 38, 40) })
        {
            var data = Assert.NotNull(Content.ItemData.Get(G(name)), $"{name}: the item's data");
            Assert.Equal((double)level, data.Get("itemLevelRange.minLevel").Number, $"{name}: level");
            Assert.Equal((double)mana, data.Get("uiValues[0].value").Number, $"{name}: mana");
        }
        Assert.Equal(1.0, Assert.NotNull(Content.ItemData.Get(G("blink-eternal")), "Eternal Blink").Get("maxStackSize").Number, "Eternal Blink: one per stack");
    }

    /// <summary>Drain Life's heal reads the two items' ids from their GUIDs; the other copies are not Drain Life.</summary>
    [KilnTest]
    public void Only_Drain_Lifes_two_items_are_Drain_Life_hits()
    {
        foreach (var copy in Copies)
        {
            var item = Assert.NotNull(Content.Items.Get(G(copy.Name)), copy.Name);
            Assert.Equal(copy.Name.StartsWith("drain-life", StringComparison.Ordinal), CoreSpells.IsDrainLife(new ItemId(item.Id)), $"{copy.Name}: a Drain Life hit");
        }
        Assert.True(!CoreSpells.IsDrainLife(ItemId.None), "no item is no Drain Life hit");
    }

    /// <summary>A quarter of the health taken heals, and the fractions of small hits add up instead of being lost.</summary>
    [KilnTest]
    public void Drain_Life_heals_a_quarter_of_the_health_it_takes_and_small_hits_add_up()
    {
        var caster = new EntityId(0x7fff_ffe0u);
        // a fraction left from an earlier run (under 1) never adds a whole point to 40's 10
        Assert.Equal(10, CoreSpells.TakeHeal(caster, 40), "40 taken heals 10");
        var healed = 0;
        for (var i = 0; i < 10; i++) healed += CoreSpells.TakeHeal(caster, 3);   // 10 hits of 3: 7.5
        Assert.InRange(healed, 7, 8, "ten hits of 3 heal 7 or 8 in all");
        Assert.Equal(0, CoreSpells.TakeHeal(caster, 0), "nothing taken heals nothing");
        Assert.Equal(0, CoreSpells.TakeHeal(caster, -5), "a heal is no hit");
    }

    /// <summary>Only a direct hit of Drain Life's beam on someone else heals, and it heals its caster: not a perk's proc, a tick of a
    /// debuff, another spell, or a hit on oneself.</summary>
    [KilnTest]
    public void Only_Drain_Lifes_own_beam_heals_and_only_its_caster()
    {
        var drain = new ItemId(Assert.NotNull(Content.Items.Get(G("drain-life")), "Drain Life").Id);
        var eternal = new ItemId(Assert.NotNull(Content.Items.Get(G("drain-life-eternal")), "Eternal Drain Life").Id);
        var other = new ItemId(Assert.NotNull(Content.Items.Get(G("fire-breath")), "Fire Breath").Id);
        var caster = new EntityId(3);
        var foe = new EntityId(0x7fff_ff00u);
        HitCause Cause(HitCauseKind kind, ItemId item, EntityId owner) => new(owner, kind, item, 0, 0, "", "test", EntityId.None);

        Assert.Equal<EntityId?>(caster, CoreSpells.DrainCaster(Cause(HitCauseKind.Direct, drain, caster), caster, foe), "the beam heals its caster");
        Assert.Equal<EntityId?>(caster, CoreSpells.DrainCaster(Cause(HitCauseKind.Direct, eternal, caster), caster, foe), "the Eternal's beam too");
        Assert.Equal<EntityId?>(caster, CoreSpells.DrainCaster(Cause(HitCauseKind.Direct, drain, EntityId.None), caster, foe), "the hit's player when the cause names none");
        Assert.Equal<EntityId?>(null, CoreSpells.DrainCaster(Cause(HitCauseKind.Direct, other, caster), caster, foe), "another spell heals nothing");
        foreach (var kind in new[] { HitCauseKind.Proc, HitCauseKind.DoT, HitCauseKind.Summon, HitCauseKind.Gem, HitCauseKind.Mod, HitCauseKind.Unknown })
            Assert.Equal<EntityId?>(null, CoreSpells.DrainCaster(Cause(kind, drain, caster), caster, foe), $"a {kind} hit naming Drain Life heals nothing");
        Assert.Equal<EntityId?>(null, CoreSpells.DrainCaster(Cause(HitCauseKind.Direct, drain, caster), caster, caster), "a hit on oneself heals nothing");
        Assert.Equal<EntityId?>(null, CoreSpells.DrainCaster(Cause(HitCauseKind.Direct, drain, EntityId.None), EntityId.None, foe), "no caster, no heal");
    }

    /// <summary>The fraction kept for a caster goes when they leave, so the next player with that entity id starts clean.</summary>
    [KilnTest]
    public void A_casters_leftover_heal_goes_when_they_leave()
    {
        var caster = new EntityId(0x7fff_ffe1u);
        Assert.Equal(0, CoreSpells.TakeHeal(caster, 2), "2 taken heals nothing yet");
        Assert.True(CoreSpells.Keeps(caster), "half a point is kept");
        CoreSpells.Forget(caster);
        Assert.True(!CoreSpells.Keeps(caster), "gone once they leave");
        Assert.Equal(0, CoreSpells.TakeHeal(caster, 2), "a new caster on that id starts from nothing");
        CoreSpells.Forget(caster);
    }

    /// <summary>A spot past the reach is pulled back along the way to it; one inside stays.</summary>
    [KilnTest]
    public void Blink_never_lands_past_its_reach()
    {
        var feet = new WorldPosition(100, 50, 100);
        var near = new WorldPosition(110, 52, 100);
        Assert.Equal(near, CoreSpells.ClampToReach(feet, near, CoreSpells.BlinkRange), "a spot in reach stays");
        var far = CoreSpells.ClampToReach(feet, new WorldPosition(160, 50, 100), CoreSpells.BlinkRange);
        Assert.InRange(feet.DistanceTo(far), CoreSpells.BlinkRange - 0.001, CoreSpells.BlinkRange + 0.001, "a far spot is pulled back to the reach");
        Assert.InRange(far.X, 124.999, 125.001, "along the way to it");
        Assert.True(CoreSpells.InReach(feet, new WorldPosition(100, 50, 100 + CoreSpells.BlinkRange + CoreSpells.Slack), CoreSpells.BlinkRange), "a landing at the reach and its slack is in reach");
        Assert.True(!CoreSpells.InReach(feet, new WorldPosition(100, 30, 125), CoreSpells.BlinkRange), "ground far below the reach is too far");
    }
}
