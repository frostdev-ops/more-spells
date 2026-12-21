using System;
using System.Collections.Generic;
using Kiln;
using Kiln.Testing;
using Assert = Kiln.Testing.Assert;

namespace MoreSpells;

public sealed class SpellLootTests
{
    [KilnTest]
    public void Guide_matches_an_Eternal_and_a_display_name_to_the_base_spell()
    {
        Assert.Equal("hunters mark", SpellGuide.Normalize("Eternal Hunter’s Mark"), "Eternal prefix and apostrophe");
        Assert.Equal("hold person", SpellGuide.Normalize("hold-person"), "block key");
        Assert.Equal("t7", SpellGuide.Normalize("T7"), "tiers");
    }

    [KilnTest]
    public void Loot_uses_the_level_of_the_source_and_one_chance_for_the_whole_table()
    {
        int[] starts = [1, 12, 15, 21, 28, 37, 46];
        for (int i = 0; i < starts.Length; i++)
        {
            Assert.Equal(i, SpellLoot.Tier(starts[i] - 0.1f), "before the next tier");
            Assert.Equal(i + 1, SpellLoot.Tier(starts[i]), "first level of the tier");
        }
        Assert.Equal(7, SpellLoot.Tier(55), "top tier");
        Assert.Equal("21–27", SpellLoot.Levels(4), "guide's Hold Person range");
        Assert.Equal("46+", SpellLoot.Levels(7), "guide's final tier");
        Assert.Equal(0, SpellLoot.Tier(float.NaN), "no level");
        Assert.Equal(0, SpellLoot.Tier(float.PositiveInfinity), "no level");

        void Check(string template, int percent, string pool)
        {
            var awards = 0;
            for (var die = 0; die < 100; die++)
            {
                var table = SpellLoot.Select(template, 23, false, die);
                if (table == null) continue;
                Assert.Equal(pool + "-t4", table, template);
                awards++;
            }
            Assert.Equal(percent, awards, template);
        }
        Check("LootChest_Random_wood", 10, "treasure");
        Check("LootChest_Random_silver_water", 25, "treasure");
        Check("LootChest_Random_gold_fog_Sarcophagus", 40, "treasure");
        Check("LootChest_Random_Gold_Locked_Pickable_T7", 40, "treasure");
        Check("LootChest_Random_HollowHall_Sarcophagus_Silver_Armor_Mage_T4", 100, "treasure");
        Check("LootChest_Random_HollowHall_Sarcophagus_gold_Weapon_Mage_T1_T2", 100, "treasure");
        Check("LootContainer_Enemy_Corpse_Drak_Mage_01", 25, "caster");
        Check("LootContainer_Enemy_Skeleton_Mage_Dungeon", 25, "caster");
        Check("LootContainer_Enemy_Fogger_HeavyMage", 25, "caster");
        Check("LootContainer_Enemy_Skeleton_Elite_Necromancer", 50, "caster");
        Check("LootContainer_Enemy_Fogger_Banshee_Elite", 50, "caster");
    }

    [KilnTest]
    public void Ordinary_enemies_storage_and_special_chests_keep_their_loot()
    {
        foreach (var name in new[] { "LootContainer_Enemy_Scavenger_Melee01", "LootContainer_Enemy_Skeleton_Melee",
            "LootChest_player_start", "LootChest_Locked_Materials", "LootChest_Random_gold_TEST",
            "LootChest_Random_gold_trigger", "LootChest_Random_goldfish", "Prop_Decoration_T1_Storage_24",
            "LootChest_Random_HollowHall_Sarcophagus_Silver_Armor_Ranger_T4" })
            Assert.True(SpellLoot.Select(name, 50, false, 0) == null, name);
        Assert.True(SpellLoot.Select(null, 50, false, 0) == null, "no entity template");
        Assert.True(SpellLoot.Select("LootChest_Random_gold", 0, false, 0) == null, "unknown level");
        Assert.True(SpellLoot.Select("LootChest_Random_gold", 50, true, 0) == null, "death event cannot pay a chest");
        Assert.Equal("caster-t1", SpellLoot.Select("LootContainer_Enemy_Skeleton_Mage", 5, true, 0), "fixed caster loot");
    }

    [KilnTest]
    public void Every_loot_table_rolls_a_single_craftable_spell_in_its_own_tier()
    {
        var spells = new HashSet<string>();
        var random = new Random(7331);
        for (var tier = 1; tier <= 7; tier++)
        foreach (var source in new[] { "treasure", "caster" })
        {
            var name = $"{source}-t{tier}";
            var table = Assert.NotNull(Blocks.Find(name, "more-spells") as LootTableHandle, name);
            var choices = new HashSet<string>();
            foreach (var entry in table.Block.Entries)
            {
                var item = entry.Item.Value;
                Assert.True(choices.Add(item) && !item.EndsWith("-eternal"), item);
                var data = Assert.NotNull(Content.ItemData.Get(item), item);
                var level = (float)data.Get("itemLevelRange.minLevel").Number;
                Assert.Equal(tier, SpellLoot.Tier(level), $"{name}: {item} at level {level}");
                Assert.NotNull(Content.Recipes.Get(item + ".recipe"), item);
                Assert.NotNull(Content.Recipes.Get(item + "-eternal.recipe"), item + " Eternal");
                if (source == "treasure")
                {
                    Assert.True(spells.Add(item), item);
                    var displayName = Assert.NotNull(Items.Lookup(item), item).DisplayName;
                    Assert.Equal(SpellGuide.Normalize(item["more-spells.".Length..]),
                        SpellGuide.Normalize(displayName), $"guide lookup for {item}");
                }
            }
            for (var i = 0; i < 12; i++)
            {
                var result = table.Roll(random);
                Assert.Equal(1, result.Count, name);
                Assert.True(choices.Contains(result[0].Item), result[0].Item);
                Assert.True(result[0].Count is >= 1 and <= 6, "sample size");
            }
        }
        Assert.Equal(73, spells.Count, "all ammo spells in treasure");
    }
}
