// SPDX-License-Identifier: MIT
// In-server tests for the conjuration and transmutation spells: `kiln test more-spells`. They read back what the blocks became in the
// running game's data (items, recipes, buffs). What a spell does when cast needs a player; the one live check here uses one if there is
// one, and skips if not.
using Kiln;
using Kiln.Testing;
using Assert = Kiln.Testing.Assert;

// These tests read the game's data through Kiln.Content, which MoreSpells.csproj does not list in <KilnServices> yet: add "Content" there
// (the lanes' report asks for it), then delete this line.
#pragma warning disable KILN108

namespace MoreSpells;

public sealed class ControlTests
{
    private const string Mod = "more-spells";
    private const long Alchemist = 0xc86873f9;
    private static string G(string block) => $"{Mod}.{block}";

    /// <summary>One spell as designed: its level, mana, what the Alchemist asks for, and the game's damage field for the kind its first
    /// hit deals (null when it has none). The numbers are the first pass of the blocks; change them together.</summary>
    private sealed record Spell(string Name, int Level, int Mana, (string Item, int Count)[] Needs, string? Damage = null);

    private static readonly Spell[] Spells =
    [
        // conjuration
        new("web", 16, 22, [("Material_T1_SpiderGland", 6), ("Material_T3_Fossilized_Bone_Dust", 2), ("Material_T1_Resin", 5)]),
        new("spike-growth", 17, 24, [("Material_T3_Bronze_Bar", 1), ("Material_T3_Ammoniak_Gland", 2), ("Material_T1_Charcoal", 5)], "physicalPierceDamage"),
        new("stinking-cloud", 22, 34, [("Material_T4_Sulfur", 5), ("Material_T4_Nitrate", 3), ("Material_T4_FellMist", 1)], "poisonDamage"),
        new("spiritual-weapon", 24, 36, [("Material_T4_Lapislazuli", 5), ("Material_T4_Iron_Bar", 1), ("Material_T4_FellMist", 1)]),
        new("goodberry", 5, 8, [("Food_T1_raw_fruit_Red_Berries", 5), ("Material_T1_Bonemeal", 2), ("Material_T1_Resin", 2)]),
        new("word-of-recall", 26, 40, [("Material_T4_Lapislazuli", 8), ("Material_T4_Nitrate", 3), ("Material_T4_FellMist", 2)]),
        // transmutation
        new("thorn-lash", 8, 8, [("Material_T1_Resin", 5), ("Material_T1_Tar", 1), ("Material_T1_Bonemeal", 2)], "physicalPierceDamage"),
        new("gust-of-wind", 15, 20, [("Material_T3_Feather", 4), ("Material_T3_Fossilized_Bone_Dust", 2), ("Material_T1_Resin", 5)]),
        new("hold-person", 25, 32, [("Material_T4_Lapislazuli", 5), ("Material_T4_Nitrate", 3), ("Material_T4_FellMist", 2)]),
        new("slow", 21, 28, [("Material_T4_Lapislazuli", 6), ("Material_T4_Nitrate", 4)]),
        new("longstrider", 6, 10, [("Material_T1_Salt", 5), ("Material_T1_Resin", 3)]),
        new("feather-fall", 7, 12, [("Material_T1_Salt", 4), ("Material_T1_Bonemeal", 2), ("Material_T1_Resin", 2)]),
        new("haste", 23, 30, [("Material_T4_Lapislazuli", 5), ("Material_T4_Sulfur", 3), ("Material_T4_Nitrate", 2)]),
        new("fly", 37, 60, [("Material_T6_Gold_Bar", 1), ("Material_T6_Green_Vitriol_Dust", 5), ("Material_T6_Aquamarine_Dust", 3)]),
        new("light", 5, 3, [("Material_T1_Resin", 1)]),
    ];

    /// <summary>The statuses, VFX and the food the spells own, by block name.</summary>
    private static readonly string[] Parts =
    [
        // statuses
        "web-stuck", "spike-growth-snagged", "goodberry-berry-fed", "word-of-recall-channel",
        "slow-slowed", "longstrider-stride", "feather-fall-ward", "haste-quickened", "haste-lethargy", "fly-flight", "fly-landing", "light-orb",
        // VFX
        "web-strands", "web-stuck-strands", "gust-of-wind-streaks", "light-orb-glow",
        // the berry
        "goodberry-berry",
    ];

    /// <summary>The statuses (each is a game buff).</summary>
    private static readonly string[] Statuses =
    [
        "web-stuck", "spike-growth-snagged", "goodberry-berry-fed", "word-of-recall-channel",
        "slow-slowed", "longstrider-stride", "feather-fall-ward", "haste-quickened", "haste-lethargy", "fly-flight", "fly-landing", "light-orb",
    ];

    [KilnTest]
    public void Blocks_loaded_with_no_errors()
    {
        var report = Blocks.Report().GetValueOrDefault(Mod);
        Assert.NotNull(report.Blocks, "the mod has blocks");
        Assert.True(report.Errors is { Count: 0 }, $"block errors: [{string.Join(" | ", report.Errors ?? [])}]");
        foreach (var spell in Spells) Assert.NotNull(Blocks.Find(spell.Name, Mod), $"block {spell.Name}");
        foreach (var part in Parts) Assert.NotNull(Blocks.Find(part, Mod), $"block {part}");
    }

    [KilnTest]
    public void Every_spell_is_an_item_of_its_level_with_its_mana_cost_and_first_hit()
    {
        foreach (var spell in Spells)
        {
            Assert.NotNull(Content.Items.Get(G(spell.Name)), $"{spell.Name}: the item");
            var data = Assert.NotNull(Content.ItemData.Get(G(spell.Name)), $"{spell.Name}: the item's data");
            Assert.Equal((double)spell.Level, data.Get("itemLevelRange.minLevel").Number, $"{spell.Name}: level");
            Assert.Equal((double)spell.Level, data.Get("itemLevelRange.maxLevel").Number, $"{spell.Name}: one level");
            // the tooltip's first row is the mana cost (the lowering puts it first, then the charge time)
            Assert.Equal((double)spell.Mana, data.Get("uiValues[0].value").Number, $"{spell.Name}: mana");
            if (spell.Damage is { } field)
                Assert.InRange(data.Get("damageSetup.distribution." + field).Number, 0.999, 1.001, $"{spell.Name}: its first hit is all {field}");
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

    [KilnTest]
    public void Every_status_is_a_buff_of_the_game_and_goodberry_makes_a_berry()
    {
        foreach (var name in Statuses)
        {
            var block = Assert.NotNull(Blocks.Find(name, Mod), $"{name}: the block");
            Assert.NotNull(Content.Buffs.Get(block.GameName), $"{name}: the game's buff ({block.GameName})");
        }
        Assert.NotNull(Content.Items.Get(G("goodberry-berry")), "the berry the Goodberry spell gives");
        // the programs that call the natives were lowered
        foreach (var name in new[] { "goodberry", "word-of-recall", "haste", "fly" })
            Assert.NotNull(Blocks.Lowered(name, Mod), $"{name}: what the block became");
        foreach (var name in new[] { "word-of-recall-channel", "haste-quickened", "fly-flight" })
            Assert.NotNull(Blocks.Lowered(name, Mod), $"{name}: what the status became");
    }

    [KilnTest]
    public void The_natives_the_blocks_run_are_live()
    {
        foreach (var native in new[] { Natives.GoodberryGive, Natives.RecallJump, Natives.HasteOn, Natives.HasteOff, Natives.FlyOn, Natives.FlyOff })
            Assert.Equal(NativeState.Live, Abilities.Natives.StateOf(native.HashFor(Mod)), $"{native.Name}: in the server's native registry");
    }

    /// <summary>The natives only post a ControlActionEvent: without MoreSpellsMod.OnLoad calling ControlSpells.Register nothing handles it,
    /// and Feather Fall and Word of Recall's memory of respawns are off too.</summary>
    [KilnTest]
    public void The_handlers_are_subscribed()
    {
        foreach (var type in new[] { typeof(ControlActionEvent), typeof(EntityFallEvent), typeof(PlayerRespawnEvent) })
            Assert.True(Events.Subscriptions.Any(s => s.Owner == Mod && s.Type == type && s.Active), $"a {type.Name} handler of {Mod}");
    }

    /// <summary>The one live check: with a player in the game, Feather Fall's ward goes on as a buff and is listed on them (what the
    /// fall handler reads). Skipped with nobody in the game.</summary>
    [KilnTest(TimeoutSeconds = 20)]
    public async Task Feather_fall_ward_goes_on_a_player_as_a_buff(TestContext t)
    {
        var player = Players.All.FirstOrDefault(p => p.InGame && !p.Entity.IsNone);
        if (player == null) { Assert.Skip("no player in the game"); return; }
        var ward = Assert.NotNull(Blocks.Find("feather-fall-ward", Mod), "the ward's block");
        await Abilities.ApplyBuff(player.Entity, ward.Guid, TimeSpan.FromSeconds(5), player.Entity);
        await t.Ticks(3);
        Assert.True(Abilities.BuffsOf(player.Entity).Any(b => b.Id == ward.Id), "the ward is among the player's buffs");
    }
}
