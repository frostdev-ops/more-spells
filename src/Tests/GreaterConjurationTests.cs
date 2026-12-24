// SPDX-License-Identifier: MIT
// Lab tests of the greater-conjuration lane (blocks/greater-conjuration.json and blocks/greater-abjuration.json): `kiln test more-spells`. They read
// back what the blocks became in the running game's data: each spell's item, level and mana, the recipe at the Alchemist, the delivery's parts as the
// block model holds them, the statuses and their shields, and each Eternal's rarity, stack, mana and five perks (four game perks, then its signature
// perk block last), and Conjure Animals' one-pair rule (src/Impacts/GreaterConjuration.cs). They cannot see a cloud, a wolf, a blade, a jump or a
// crater: nothing drawn or done in the world is checked here.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Kiln;
using Kiln.Testing;
using Assert = Kiln.Testing.Assert;

namespace MoreSpells;

public sealed class GreaterConjurationTests
{
    private const string Mod = "more-spells";
    private const long Alchemist = 0xc86873f9L;
    private static string G(string name) => $"{Mod}.{name}";

    /// <param name="Name">The spell's block (the Eternal's item is <c>Name-eternal</c>).</param>
    /// <param name="Level">The ammo spell's item level.</param>
    /// <param name="Mana">Its mana cost.</param>
    /// <param name="EternalLevel">The Eternal's item level.</param>
    /// <param name="EternalMana">The Eternal's mana cost.</param>
    /// <param name="Needs">What the Alchemist takes for 20 ammo spells.</param>
    /// <param name="EternalNeeds">What it takes for the Eternal: 20 of the ammo spell and rare materials of a higher tier.</param>
    /// <param name="Perks">The Eternal's five perks: four game perks by name, then its signature perk's block.</param>
    private sealed record Spell(string Name, int Level, int Mana, int EternalLevel, int EternalMana,
        (string Item, int Count)[] Needs, (string Item, int Count)[] EternalNeeds, string[] Perks);

    private static readonly Spell[] Spells =
    [
        new("cloudkill", 29, 150, 45, 180,
            [("Material_T5_Amethyst", 2), ("Material_T5_Obsidian", 1), ("Material_T5_ChitinPowder", 2), ("Material_T3_ShroudAdhesive", 2)],
            [(G("cloudkill"), 20), ("Material_T7_Moonstone", 4), ("Material_T7_Diamond_Dust", 4), ("Material_T7_Sparkling_Dust", 3)],
            ["Perk_Mana_Cost_Mod_10", "Perk_Increase_Crit_Chance_Magic_5", "Perk_Resistance_Poison_T1", "Perk_Max_Adder_Mana_T7", "cloudkill-miasma"]),
        new("conjure-animals", 28, 115, 45, 135,
            [("Material_T5_Amethyst", 2), ("Material_T5_Obsidian", 2), ("Material_T5_ChitinPowder", 1), ("Material_T3_ShroudAdhesive", 1)],
            [(G("conjure-animals"), 20), ("Material_T7_Moonstone", 3), ("Material_T7_Diamond_Dust", 3), ("Material_T7_Celesthium_Bar", 2)],
            ["Perk_Mana_Cost_Mod_10", "Perk_Max_Adder_Health_T7", "Perk_Max_Adder_Stamina_T7", "Perk_Recharge_Mana_T7", "conjure-animals-pack-tactics"]),
        new("blade-barrier", 37, 150, 47, 180,
            [("Material_T6_Gold_Bar", 2), ("Material_T6_Green_Vitriol_Dust", 2), ("Material_T6_Aquamarine_Dust", 1)],
            [(G("blade-barrier"), 20), ("Material_T7_Moonstone", 3), ("Material_T7_Celesthium_Bar", 3), ("Material_T7_Sparkling_Dust", 3)],
            ["Perk_Mana_Cost_Mod_10", "Perk_DamageMod_Cut_All_Physical_10", "Perk_Resistance_Cut_T1", "Perk_Max_Adder_Health_T7", "blade-barrier-razor-ward"]),
        new("dimension-door", 38, 110, 46, 130,
            [("Material_T6_Gold_Bar", 1), ("Material_T6_Aquamarine_Dust", 3), ("Material_T6_Green_Vitriol_Dust", 1)],
            [(G("dimension-door"), 20), ("Material_T7_Moonstone", 3), ("Material_T7_Diamond_Dust", 3), ("Material_T7_Sparkling_Dust", 4)],
            ["Perk_Mana_Cost_Mod_10", "Perk_Recharge_Mana_T7", "Perk_Max_Adder_Mana_T7", "Perk_Max_Adder_Stamina_T7", "dimension-door-slipstream"]),
        new("earthquake", 46, 270, 50, 320,
            [("Material_T7_Moonstone", 3), ("Material_T7_Diamond_Dust", 2), ("Material_T7_Celesthium_Bar", 2)],
            [(G("earthquake"), 20), ("Material_T7_LavaPlant_Magma_Gel", 6), ("Material_T7_Celesthium_Bar", 4), ("Material_T7_Sparkling_Dust", 4)],
            ["Perk_Mana_Cost_Mod_10", "Perk_DamageMod_Blunt_All_Physical_10", "Perk_Max_Adder_Health_T7", "Perk_Resistance_Blunt_T1", "earthquake-tremor"]),
        new("shape-earth", 6, 10, 16, 12,
            [("Material_T1_Resin", 3), ("Material_T1_Tar", 2), ("Material_T1_Bonemeal", 2)],
            [(G("shape-earth"), 20), ("Material_T3_Bronze_Bar", 3), ("Material_T3_Fossilized_Bone_Dust", 4), ("Material_T3_Ammoniak_Gland", 3)],
            ["Perk_Mana_Cost_Mod_5", "Perk_Max_Adder_Mana_T3", "Perk_Recharge_Mana_T3", "Perk_Max_Adder_Health_T3", "shape-earth-stone-skin"]),
        new("false-life", 13, 20, 22, 24,
            [("Material_T2_Amber", 3), ("Material_T2_Glow_Dust", 2), ("Material_T2_CorruptedBoarTusk", 1)],
            [(G("false-life"), 20), ("Material_T4_Lapislazuli", 4), ("Material_T4_FellMist", 2), ("Material_T4_Sulfur", 3)],
            ["Perk_Mana_Cost_Mod_5", "Perk_Max_Adder_Health_T4", "Perk_Recharge_Health_T4", "Perk_Recharge_Mana_T4", "false-life-vital-surge"]),
        new("armor-of-agathys", 17, 35, 29, 42,
            [("Material_T3_Bronze_Bar", 1), ("Material_T3_Fossilized_Bone_Dust", 2), ("Material_T3_Ammoniak_Gland", 1), ("Material_T1_Salt", 4)],
            [(G("armor-of-agathys"), 20), ("Material_T5_Amethyst", 4), ("Material_T5_Obsidian", 3), ("Material_T5_ChitinPowder", 3)],
            ["Perk_Mana_Cost_Mod_5", "Perk_DamageMod_Ice_All_Magical_10", "Perk_Resistance_Ice_T1", "Perk_Max_Adder_Health_T5", "armor-of-agathys-hoarfrost"]),
    ];

    /// <summary>The statuses the lane owns and how long each lasts.</summary>
    private static readonly (string Name, double Seconds)[] Statuses =
    [
        ("cloudkill-choked", 1.5), ("cloudkill-miasma-poison", 4), ("conjure-animals-hunted", 6), ("blade-barrier-gashed", 5),
        ("false-life-ward", 600), ("armor-of-agathys-frost", 600),
    ];

    private static readonly string[] Perks =
        ["cloudkill-miasma", "conjure-animals-pack-tactics", "blade-barrier-razor-ward", "dimension-door-slipstream", "earthquake-tremor",
         "shape-earth-stone-skin", "false-life-vital-surge", "armor-of-agathys-hoarfrost"];

    private static SpellBlock SpellOf(string name)
    {
        var handle = Assert.NotNull(Blocks.Find(name, Mod) as BlockHandle<SpellBlock>, $"{name}: a spell block");
        return handle.Block;
    }

    private static T DeliveryOf<T>(string name) where T : class =>
        Assert.NotNull(SpellOf(name).Delivery as T, $"{name}: a {typeof(T).Name} delivery");

    private static StatusBlock StatusOf(string name) =>
        Assert.NotNull(Blocks.Find(name, Mod) as BlockHandle<StatusBlock>, $"{name}: a status block").Block;

    /// <summary>The game's damage formula, as Kiln solves it (docs/kiln/modding/item-blocks.md, "What is derived"): the tooltip's number.</summary>
    private static int PowerOf(string item, int level)
    {
        var data = Assert.NotNull(Content.ItemData.Get(G(item)), $"{item}: the item's data");
        return (int)((float)(int)(10 * 0.15f * level + 10) * (float)data.Get("damageSetup.dmgMod").Number * (float)data.Get("damageSetup.speedMod").Number);
    }

    [KilnTest]
    public void The_blocks_of_both_schools_loaded_with_no_errors()
    {
        var report = Blocks.Report().GetValueOrDefault(Mod);
        Assert.NotNull(report.Blocks, "the mod has blocks");
        Assert.True(report.Errors is { Count: 0 }, $"block errors: [{string.Join(" | ", report.Errors ?? [])}]");
        foreach (var spell in Spells) Assert.NotNull(Blocks.Find(spell.Name, Mod), $"block {spell.Name}");
        foreach (var (name, _) in Statuses) Assert.NotNull(Blocks.Find(name, Mod), $"status block {name}");
        foreach (var perk in Perks) Assert.NotNull(Blocks.Find(perk, Mod), $"perk block {perk}");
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
            Assert.True(spell.EternalMana >= spell.Mana && spell.EternalLevel > spell.Level, $"{spell.Name}: the Eternal costs at least as much mana and is of a higher level");
        }
    }

    /// <summary>Only Earthquake's first shock is a main hit that follows the item's power (the tick is flat, as every other spell's damage here is):
    /// 90 on the ammo spell at level 46 and 135 (1.5x) on the Eternal at level 50, in blunt damage (a stone hit hurts no creature).</summary>
    [KilnTest]
    public void Earthquakes_first_shock_is_its_power_in_blunt_damage_and_the_Eternals_is_one_and_a_half_times_it()
    {
        Assert.InRange(PowerOf("earthquake", 46), 89, 91, "Earthquake: the first shock");
        Assert.InRange(PowerOf("earthquake-eternal", 50), 134, 136, "Eternal Earthquake: the first shock");
        foreach (var name in new[] { "earthquake", "earthquake-eternal" })
        {
            var data = Assert.NotNull(Content.ItemData.Get(G(name)), $"{name}: the item's data");
            Assert.InRange(data.Get("damageSetup.distribution.physicalBluntDamage").Number, 0.999, 1.001, $"{name}: blunt");
        }
    }

    [KilnTest]
    public void Every_spell_is_crafted_at_the_Alchemist_and_an_Eternal_takes_twenty_of_its_ammo_spell_and_rare_materials()
    {
        foreach (var spell in Spells)
        {
            foreach (var (name, makes, needs) in new[] { (spell.Name, 20, spell.Needs), (spell.Name + "-eternal", 1, spell.EternalNeeds) })
            {
                var recipe = Assert.NotNull(Content.Recipes.Get(G(name) + ".recipe"), $"{name}: the recipe");
                Assert.Equal(Alchemist, recipe.Get("workshopId").Integer, $"{name}: the Alchemist");
                Assert.Equal(needs.Length, recipe.Inputs.Count, $"{name}: how many ingredients");
                foreach (var (item, count) in needs)
                    Assert.True(recipe.Inputs.Contains(RecipeStack.Of(item, count)), $"{name}: {count} of {item}");
                Assert.Equal(1, recipe.Outputs.Count, $"{name}: one output");
                Assert.Equal(RecipeStack.Of(G(name), makes), recipe.Outputs[0], $"{name}: makes {makes}");
            }
            Assert.True(spell.EternalNeeds.Length >= 4, $"{spell.Name}: the Eternal takes the ammo spell and three rare materials");
        }
    }

    [KilnTest]
    public void Every_Eternal_is_one_Legendary_item_with_four_stat_perks_and_its_signature_perk_last()
    {
        foreach (var spell in Spells)
        {
            var name = spell.Name + "-eternal";
            var data = Assert.NotNull(Content.ItemData.Get(G(name)), $"{name}: the item's data");
            Assert.Equal(1.0, data.Get("maxStackSize").Number, $"{name}: one per stack");
            Assert.Equal("Legendary", data.Get("rarity").Name, $"{name}: rarity");
            Assert.True((data.Get("flags").Name ?? "").Contains("HasPIDE"), $"{name}: an item entity of its own, as the game's Eternals ({data.Get("flags").Name})");
            Assert.True(Assert.NotNull(Content.ItemData.Get(G(spell.Name)), spell.Name).Get("maxStackSize").Number > 1, $"{spell.Name}: an ammo spell stacks");
            for (var i = 0; i < 5; i++)
            {
                var perk = spell.Perks[i];
                var want = i < 4
                    ? Assert.NotNull(Content.Perks.Get(perk), $"{name}: the game's perk {perk}").Guid
                    : Assert.NotNull(Blocks.Find(perk, Mod), $"{name}: the signature perk block {perk}").Guid;
                Assert.Equal(want, data.Get($"perkReferences[{i}]").Guid, $"{name}: perk {i} ({perk})");
            }
        }
    }

    /// <summary>The perk blocks do what their text says: a stat while the spell is selected, or an effect on a hit taken or a kill. None waits on a
    /// hit of the caster's own (with a summon or a shield selected the staff lands none) except Tremor, whose kill is the first shock's.</summary>
    [KilnTest]
    public void Every_signature_perk_does_what_its_text_says()
    {
        PerkBlock P(string name) => Assert.NotNull(Blocks.Find(name, Mod) as BlockHandle<PerkBlock>, $"{name}: a perk block").Block;
        EffectBlock One(IEnumerable<EffectRef>? effects, string what)
        {
            var list = Assert.NotNull(effects, what).ToList();
            Assert.Equal(1, list.Count, $"{what}: one effect");
            return Assert.NotNull(list[0].Inline, $"{what}: an inline effect");
        }
        void Puts(EffectBlock e, string status, double seconds, string what)
        {
            var apply = Assert.NotNull(e.Applies, $"{what}: a status");
            Assert.True(apply.Status.Name is { } n && (n == status || n.EndsWith(":" + status)), $"{what}: {status} ({apply.Status.Name})");
            Assert.InRange(apply.Seconds ?? 0, seconds - 0.001, seconds + 0.001, $"{what}: {seconds} s");
        }

        Puts(One(P("cloudkill-miasma").OnHitTaken, "Miasma, on a hit taken"), "cloudkill-miasma-poison", 4, "Miasma");
        var pack = P("conjure-animals-pack-tactics");
        Assert.True(pack.OnHit is null || !pack.OnHit.Any(), "Pack Tactics waits on no hit of the caster's: with it selected they land none");
        var mark = One(pack.OnHitTaken, "Pack Tactics, on a hit taken");
        Puts(mark, "conjure-animals-hunted", 6, "Pack Tactics");
        Assert.True(mark.Chance is null or >= 1, "every attacker is marked");
        Puts(One(P("blade-barrier-razor-ward").OnHitTaken, "Razor Ward, on a hit taken"), "blade-barrier-gashed", 5, "Razor Ward");
        var tremor = Assert.NotNull(One(P("earthquake-tremor").OnKill, "Tremor, on a kill").Area, "Tremor: an area");
        Assert.InRange((double)tremor.Radius, 4.999, 5.001, "Tremor: 5 m");
        var shake = Assert.NotNull(tremor.Effects[0].Inline, "Tremor: an inline effect");
        Assert.True(shake.Damage is { Flat: true } && shake.Flinch == Flinch.Heavy, "Tremor: a flat hit that knocks down");
        var frost = One(P("armor-of-agathys-hoarfrost").OnHitTaken, "Hoarfrost, on a hit taken");
        Assert.InRange(Assert.NotNull(frost.Damage, "Hoarfrost: ice").Ice, 4.999, 5.001, "Hoarfrost: 5 ice");
        Assert.True(frost.Damage!.Flat, "Hoarfrost: a flat 5");
        Assert.NotNull(frost.Applies, "Hoarfrost: the frost slow");
        Assert.InRange(P("dimension-door-slipstream").Modifies[Stat.SpellChargeTime], -0.351, -0.349, "Slipstream: a 35% shorter charge");
        Assert.InRange(P("shape-earth-stone-skin").Modifies[Stat.PhysicalArmor], 19.999, 20.001, "Stone Skin: +20 physical armor");
        Assert.InRange(P("false-life-vital-surge").Modifies[Stat.MaxHealth], 39.999, 40.001, "Vital Surge: +40 max health");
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

    /// <summary>The two shields: the pool they soak, and that casting again refills it (a reapplication keeps the pool's remainder only while
    /// <c>Refreshes</c> is on). Armor of Agathys hurts and slows whoever dealt a hit it soaked; False Life only soaks.</summary>
    [KilnTest]
    public void The_two_shields_soak_their_pool_and_are_refilled_by_casting_again()
    {
        var life = StatusOf("false-life-ward");
        Assert.Equal(30, Assert.NotNull(life.Absorbs, "False Life soaks").Amount, "False Life: the pool");
        Assert.True(!life.Refreshes, "False Life: a new cast refills the pool");
        Assert.Equal(StatusKind.Buff, life.Kind, "False Life: a buff");
        Assert.True(life.Absorbs!.OnAbsorb is not { Count: > 0 }, "False Life: nothing happens to the attacker");

        var agathys = StatusOf("armor-of-agathys-frost");
        var shield = Assert.NotNull(agathys.Absorbs, "Armor of Agathys soaks");
        Assert.Equal(40, shield.Amount, "Armor of Agathys: the pool");
        Assert.True(!agathys.Refreshes, "Armor of Agathys: a new cast refills the pool");
        var onAbsorb = Assert.NotNull(shield.OnAbsorb, "Armor of Agathys: what whoever dealt the hit takes");
        Assert.True(onAbsorb.Skip(1).All(e => e.Inline is { Damage: null, Applies: null, Heal: null, Vfx: not null }), "one effect that does something, the rest only shows");
        var effect = Assert.NotNull(onAbsorb[0].Inline, "an inline effect");
        Assert.InRange(Assert.NotNull(effect.Damage, "ice damage").Ice, 9.999, 10.001, "10 ice damage");
        Assert.True(effect.Damage!.Flat, "a flat 10, whatever the attacker's level");
        Assert.NotNull(effect.Applies, "the frost slow");
    }

    [KilnTest]
    public void Cloudkill_is_a_poison_cloud_that_drifts_forward_for_eighteen_seconds()
    {
        var spell = SpellOf("cloudkill");
        var zone = DeliveryOf<ZoneBlock>("cloudkill");
        Assert.InRange((double)zone.Radius, 5.999, 6.001, "radius");
        Assert.InRange(zone.Seconds, 17.999, 18.001, "18 seconds");
        Assert.InRange(zone.TickEvery, 0.999, 1.001, "every second");
        var moves = Assert.NotNull(zone.Moves, "it drifts");
        Assert.InRange((double)moves.Speed, 0.799, 0.801, "0.8 m a second: 14.4 m in all");
        Assert.True(moves.Toward == ZoneToward.Forward, "forward");
        Assert.True(!zone.FollowsCaster, "it does not follow the caster");
        var hit = Assert.NotNull(zone.Effects[0].Inline, "an inline effect");
        var damage = Assert.NotNull(hit.Damage, "poison damage");
        Assert.InRange(damage.Poison, 17.999, 18.001, "18 poison");
        Assert.True(damage.Flat, "a flat tick");
        // 1.5% of the foe's maximum health, at most 12, at most 5 on a boss (Kiln's own arithmetic, as a hit takes it)
        Assert.InRange(damage.MaxHealthShareFor(600, CreatureRank.Ordinary).Poison, 8.999f, 9.001f, "1.5% of 600");
        Assert.InRange(damage.MaxHealthShareFor(50_000, CreatureRank.Ordinary).Poison, 11.999f, 12.001f, "capped at 12");
        Assert.InRange(damage.MaxHealthShareFor(50_000, CreatureRank.Boss).Poison, 4.999f, 5.001f, "5 on a boss");
        Assert.NotNull(hit.Applies, "the choking slow");
        // the cloud is the look player's: it goes with the zone, at its speed, until it ends
        var cloud = Assert.NotNull(LookData.Mine.Spells.GetValueOrDefault("cloudkill"), "its show").Place;
        Assert.True(cloud.Count > 0 && cloud.All(p => p.Moves is { } m && Math.Abs(m.Speed - moves.Speed) < 0.001 && p.Seconds == 0), "the cloud is drawn, and drifts with it");
        Assert.NotNull(spell.Eternal, "it has an Eternal");
    }

    [KilnTest]
    public void Conjure_Animals_calls_two_allied_wolves_for_a_minute()
    {
        var summon = DeliveryOf<SummonBlock>("conjure-animals");
        Assert.Equal("Enemy_Wildbeast_wolf_earlygame", summon.Template.Value, "a wolf");
        Assert.Equal(2, summon.Count, "two");
        Assert.True(summon.Max == 2 && summon.OnMax == SummonOverflow.ReplaceOldest, "the delivery itself cannot stack more wolves");
        Assert.InRange(summon.Seconds ?? 0, 59.999, 60.001, "60 seconds");
        // the faction type is the Creatures service's, which MoreSpells.csproj does not list: read by name
        Assert.Equal("PlayerAlly", summon.Side?.ToString(), "on the players' side");
        Assert.InRange(summon.Seconds ?? 0, GreaterConjuration.WolvesSeconds - 0.001, GreaterConjuration.WolvesSeconds + 0.001,
            "the one-pair wait is the wolves' time");
    }

    /// <summary>One pair of wolves per caster: after a release neither item starts again until the wolves' minute is up.</summary>
    [KilnTest]
    public void Conjure_Animals_calls_one_pair_at_a_time()
    {
        const long now = 1_000_000;
        Assert.True(GreaterConjuration.Ready(null, now), "a caster who never called wolves may");
        Assert.True(!GreaterConjuration.Ready(now + 1, now), "not while the last pair's minute runs");
        Assert.True(GreaterConjuration.Ready(now, now), "again the moment it is up");
        var spell = Assert.NotNull(Blocks.Find("conjure-animals", Mod) as SpellHandle, "conjure-animals: a spell");
        var eternal = Assert.NotNull(spell.Eternal, "its Eternal");
        foreach (var item in new[] { spell.Id, eternal.Id })
            Assert.True(GreaterConjuration.IsConjureAnimals(new ItemId(item)), $"{item:x8}: held to one pair (the ids are found a step after load)");
        Assert.True(!GreaterConjuration.IsConjureAnimals(new ItemId(Assert.NotNull(Blocks.Find("cloudkill", Mod), "cloudkill").Id)), "another spell is not");
        Assert.True(!GreaterConjuration.IsConjureAnimals(ItemId.None), "no spell is not");
    }

    [KilnTest]
    public void Blade_Barrier_is_a_ring_around_the_caster_that_follows_them()
    {
        var zone = DeliveryOf<ZoneBlock>("blade-barrier");
        Assert.True(zone.Shape == AreaShape.Ring, "a ring");
        Assert.InRange((double)zone.Radius, 2.399, 2.401, "out to 2.4 m, just past the sword tips");
        Assert.InRange((double)zone.Inner, 1.099, 1.101, "from 1.1 m, just inside the pommels");
        Assert.True(zone.Radius > GreaterConjuration.SwordsTo && zone.Radius - GreaterConjuration.SwordsTo < 0.3f, "the cut ends just past the tips");
        Assert.True(zone.Inner < GreaterConjuration.SwordsFrom && GreaterConjuration.SwordsFrom - zone.Inner < 0.3f, "and starts just inside the pommels");
        Assert.True(zone.FollowsCaster, "it follows the caster");
        Assert.True(zone.Moves == null && zone.At == PlaceAt.Here, "it neither drifts nor lands at the aim");
        Assert.InRange(zone.Seconds, 14.999, 15.001, "15 seconds");
        Assert.InRange(zone.Seconds, GreaterConjuration.BarrierSeconds - 0.001, GreaterConjuration.BarrierSeconds + 0.001,
            "the ring of blades shows for as long as the zone lasts");
        Assert.Equal("kit-wave-dust", zone.Vfx?.Name, "the zone itself shows the dust of its start: the ring of blades is played on the caster");
        Assert.InRange(zone.TickEvery, 0.499, 0.501, "every half second");
        Assert.Equal("kit-slash", zone.Effects[0].Inline?.Vfx?.Name, "the victim gets the short silver cut");
        Assert.True(zone.Effects.Skip(1).All(e => e.Inline is { Damage: null, Applies: null, Vfx: not null }), "one cut a tick, the rest only shows");
        var hit = Assert.NotNull(zone.Effects[0].Inline?.Damage, "cut damage");
        Assert.InRange(hit.Cut, 11.999, 12.001, "12 cut");
        Assert.True(hit.Flat, "a flat tick");
    }

    [KilnTest]
    public void Blade_Barrier_has_six_evenly_spaced_blades_at_one_turn_per_three_seconds()
    {
        var fx = Assert.NotNull(Blocks.Find("blade-barrier-whirl", "more-spells") as BlockHandle<VfxBlock>);
        var blades = fx.Block.Particles!.Select(p => p.Shader?.Constants)
            .Where(c => c is [3, _, _, _, _, 0, _, _]).ToArray();
        Assert.Equal(6, blades.Length);
        for (int i = 0; i < blades.Length; ++i)
        {
            Assert.InRange(Math.Abs(blades[i]![4] - i * Math.Tau / 6), 0, 0.001);
            Assert.InRange(Math.Abs(blades[i]![3] * 3 - Math.Tau), 0, 0.001);
        }
    }

    /// <summary>Dimension Door jumps with Blink's native (src/Impacts/CoreSpells.cs), not Kiln's teleport effect: no teleport and nothing at the
    /// aim in its block (so none of the aim cache's ranges), its own row of the jump table (120 m for both versions), a long cast, a flash where
    /// the caster leaves, and text that gives the reach, the closed doors and the charge back.</summary>
    [KilnTest]
    public void Dimension_Door_jumps_up_to_120_m_with_Blinks_safe_jump_after_a_long_cast()
    {
        var spell = SpellOf("dimension-door");
        Assert.InRange(spell.Cast.ChargeSeconds ?? 0, 2.499, 2.501, "a 2.5 s cast");
        var self = DeliveryOf<SelfBlock>("dimension-door");
        var effects = self.Effects.Select(e => e.Inline).ToList();
        Assert.True(effects.All(e => e?.Teleport == null), "no Kiln teleport effect: it sees no doors and gives nothing back");
        Assert.True(effects.All(e => e?.At != PlaceAt.Aim), "nothing at the aim: the block asks the aim cache for no range");
        var run = Assert.NotNull(effects.FirstOrDefault(e => e?.Run != null)?.Run, "the jump's native");
        Assert.True((run.FullName ?? run.Name).EndsWith("Blink"), $"Blink's native, no slot of its own ({run.FullName ?? run.Name})");
        Assert.True(effects.Any(e => e?.Vfx != null), "a flash where they leave");
        Assert.InRange(CoreSpells.DoorJump.Range, 119.999, 120.001, "120 m");
        Assert.InRange(CoreSpells.DoorJump.EternalRange, 119.999, 120.001, "the Eternal's 120 m");
        Assert.Equal("dimension-door", CoreSpells.DoorJump.Block, "a failed jump gives back a Dimension Door");
        var text = spell.Description ?? "";
        Assert.True(text.Contains("120 m") && text.Contains("closed door") && text.Contains("keep the charge"),
            "the text gives the reach, says a closed door stops it, and that a failed jump keeps the charge");
        var twin = Assert.NotNull(Assert.NotNull(Blocks.Find("dimension-door", Mod) as SpellHandle, "the spell").Eternal, "an eternal twin");
        Assert.True(CoreSpells.JumpOf(new ItemId(twin.Id)) is { Eternal: true } j && j.Spell == CoreSpells.DoorJump, "the twin jumps as Eternal Dimension Door");
    }

    /// <summary>Dimension Door's doorway (src/Impacts/DimensionPortals.cs): a player walking into one door comes out of the other, and no
    /// door takes them again until they have stepped out of both, so the one who came through (or the caster, who lands in the far door)
    /// is never bounced back; a player jumping through counts, one far off or deep below does not. The text says the doors are there.</summary>
    [KilnTest]
    public void Dimension_Doors_doorway_takes_a_player_through_once_until_they_step_out()
    {
        var a = new WorldPosition(100, 50, 100);
        var b = new WorldPosition(200, 60, 180);
        var pair = new DimensionPortals.Pair(new EntityId(1), a, b, long.MaxValue);
        pair.MustLeave.Add(new EntityId(1));
        var friend = new EntityId(2);
        Assert.True(DimensionPortals.Through(pair, friend, a with { X = 103 }) == null, "3 m away: no door");
        Assert.True(DimensionPortals.Through(pair, friend, a with { Y = 52 }) is { } to && to == b, "in door A (a jump through it): out of B");
        Assert.True(DimensionPortals.Through(pair, friend, b) == null, "standing in B on arrival: not sent back");
        Assert.True(DimensionPortals.Through(pair, friend, b with { X = 201 }) == null, "1 m from B: still not clear of it");
        Assert.True(DimensionPortals.Through(pair, friend, b with { X = 203 }) == null, "3 m from B: clear of both");
        Assert.True(DimensionPortals.Through(pair, friend, b with { X = 200.5 }) is { } back && back == a, "back into B: out of A");
        Assert.True(DimensionPortals.Through(pair, new EntityId(1), b) == null, "the caster, who landed in B, isn't sent back");
        Assert.True(!DimensionPortals.InDoor(a, a with { Y = 49 }), "a metre below the door's foot: not in it");
        Assert.InRange(DimensionPortals.Seconds, 19.999, 20.001, "the doors stand 20 s");
        var text = SpellOf("dimension-door").Description ?? "";
        Assert.True(text.Contains("door") && text.Contains("20 seconds") && text.Contains("walks into one"), "the text tells of the doorway");
    }

    [KilnTest]
    public void Portal_openings_face_each_other_and_stay_upright()
    {
        var start = new WorldPosition(21, 800, 30);
        var end = new WorldPosition(24, 830, 26);
        var rotation = DimensionPortals.Facing(start, end);
        var back = DimensionPortals.Facing(end, start);
        var normal = Vector3.Transform(Vector3.UnitZ, rotation);
        Assert.True(Vector3.Distance(normal, new Vector3(0.6f, 0, -0.8f)) < 0.0001f);
        Assert.True(Vector3.Distance(Vector3.Transform(Vector3.UnitZ, back), -normal) < 0.0001f);
        Assert.True(Vector3.Distance(Vector3.Transform(Vector3.UnitY, rotation), Vector3.UnitY) < 0.0001f);
        Assert.True(float.IsFinite(DimensionPortals.Facing(start, start with { Y = 845 }).W));
    }

    [KilnTest]
    public void Jumping_inside_a_door_does_not_rearm_it()
    {
        var a = new WorldPosition(100, 50, 100);
        var b = new WorldPosition(200, 60, 180);
        var player = new EntityId(2);
        var pair = new DimensionPortals.Pair(player, a, b, long.MaxValue);
        Assert.True(DimensionPortals.Through(pair, player, a) == b, "walk into A");
        var jump = b with { Y = b.Y + 2 };
        Assert.True(DimensionPortals.Through(pair, player, jump) == null, "jump inside B");
        Assert.True(DimensionPortals.Through(pair, player, b) == null, "land inside B without bouncing back");
        DimensionPortals.Through(pair, player, b with { X = b.X + 2 });
        Assert.True(DimensionPortals.Through(pair, player, b) == a, "walk out and back in");
    }

    /// <summary>Earthquake's crater: one soft-ground dig at the aim per cast (the spell's onCast), never one per foe, that fills back in at a restart
    /// outside a base; the caster digs, so a build right or a protection zone stops it. The shocks are blunt damage, never a stone hit (which hurts
    /// no creature): a heavy first shock, then a flat stagger.</summary>
    [KilnTest]
    public void Earthquake_is_a_ten_second_zone_at_the_aim_that_shocks_knocks_down_and_digs_one_crater()
    {
        var zone = DeliveryOf<ZoneBlock>("earthquake");
        Assert.InRange((double)zone.Radius, 14.999, 15.001, "15 m");
        Assert.InRange(zone.Seconds, 9.999, 10.001, "10 seconds");
        Assert.InRange(zone.TickEvery, 1.999, 2.001, "every 2 seconds");
        Assert.True(zone.At == PlaceAt.Aim, "at the aim");
        Assert.InRange((double)zone.AimRange, 39.999, 40.001, "40 m at most");
        Assert.Equal(1, zone.OnStart?.Count ?? 0, "one first shock");
        var start = Assert.NotNull(zone.OnStart![0].Inline, "the first shock");
        var shock = Assert.NotNull(start.Damage, "blunt damage");
        Assert.InRange(shock.Blunt, 89.999, 90.001, "90 blunt");
        Assert.True(!shock.Flat, "it follows the item's power, so the Eternal's is bigger");
        Assert.True(start.Flinch == Flinch.Heavy, "a heavy flinch");
        Assert.True(start.Dig == null, "no dig per foe: the count of craters would grow with the crowd");
        var tick = Assert.NotNull(zone.Effects[0].Inline, "the shaking");
        Assert.Equal(1, zone.Effects.Count, "one shaking effect");
        Assert.InRange(Assert.NotNull(tick.Damage, "blunt damage").Blunt, 14.999, 15.001, "15 blunt");
        Assert.True(tick.Damage!.Flat, "a flat tick");
        Assert.True(tick.Flinch == Flinch.Medium, "a stagger, not a knockdown every 2 s");
        Assert.True(tick.Dig == null, "the ticks do not dig");
        var onCast = Assert.NotNull(SpellOf("earthquake").OnCast, "the crater, on the cast");
        // beside it the cast's sound and dust
        var crater = Assert.NotNull(onCast.Select(e => e.Inline).Single(e => e?.Dig != null), "one dig on the cast");
        Assert.True(onCast.All(e => e.Inline is { Damage: null, Applies: null, Area: null }), "nothing on the cast hits anybody");
        Assert.True(crater.At == PlaceAt.Aim, "at the aim");
        Assert.InRange((double)(crater.AimRange ?? 0), 39.999, 40.001, "the zone's 40 m, so both land on the same point");
        var dig = Assert.NotNull(crater.Dig, "a crater where it lands");
        Assert.True(dig.Strength == DigStrength.Soft, "soft ground only");
        Assert.InRange((double)dig.Radius, 1.999, 2.001, "a 2 m crater");
        Assert.True(!dig.Along, "no tunnel");
        Assert.True(!dig.Keep, "it fills back in at a restart outside a base, as the game's bomb craters do");
        // things take it (0.3.5), creatures have no weakness to wood, stone or metal damage
        Assert.True(shock is { Wood: 7, Stone: 23, Metal: 7 } && tick.Damage is { Wood: 7, Stone: 14, Metal: 7 }, "stone breaks the most");
    }

    [KilnTest]
    public void Shape_Earth_digs_a_one_metre_ball_of_soft_ground_at_the_aim_and_never_raises_ground()
    {
        var self = DeliveryOf<SelfBlock>("shape-earth");
        var dig = Assert.NotNull(self.Effects.Select(e => e.Inline).FirstOrDefault(e => e?.Dig != null), "a dig");
        Assert.True(dig.At == PlaceAt.Aim, "at the aim");
        Assert.InRange((double)(dig.AimRange ?? 0), 19.999, 20.001, "20 m");
        Assert.InRange((double)dig.Dig!.Radius, 0.499, 0.501, "a 1 m ball (0.5 m radius)");
        Assert.True(dig.Dig.Strength == DigStrength.Soft, "soft ground only");
        Assert.True(!dig.Dig.Along, "no tunnel");
        Assert.True(SpellOf("shape-earth").Description?.Contains("dig", StringComparison.OrdinalIgnoreCase) == true, "the text says it digs");
    }
}
