// SPDX-License-Identifier: MIT
// In-server tests for the abjuration, healing and martial spells: `kiln test more-spells`. They read back what the blocks became in the
// running game's data (items, recipes, buffs). What a spell does when cast needs a player; the two live checks here use one if there is
// one, and skip if not.
using Kiln;
using Kiln.Testing;
using Assert = Kiln.Testing.Assert;

namespace MoreSpells;

public sealed class SupportTests
{
    private const string Mod = "more-spells";
    private const long Alchemist = 0xc86873f9;
    private static string G(string block) => $"{Mod}.{block}";

    /// <summary>One spell as designed: its level, mana, and what the Alchemist asks for; and its Eternal twin's level and mana. None of these
    /// spells deals a first hit of its own, so there is no damage field to read back; their numbers are in the statuses and effects. The numbers
    /// are the first pass of the blocks; change them together.</summary>
    private sealed record Spell(string Name, int Level, int Mana, (string Item, int Count)[] Needs, int EternalLevel, int EternalMana);

    private static readonly Spell[] Spells =
    [
        // abjuration
        new("mage-armor", 8, 24, [("Material_T1_Resin", 6), ("Material_T1_Bonemeal", 3), ("Material_T1_Salt", 2)], 10, 38),
        new("elemental-ward", 13, 30, [("Material_T2_Amber", 4), ("Material_T2_Glow_Dust", 1), ("Material_T2_CorruptedBoarTusk", 1)], 15, 42),
        new("lesser-restoration", 16, 35, [("Material_T3_Fossilized_Bone_Dust", 3), ("Material_T3_Bronze_Bar", 1), ("Material_T3_Ammoniak_Gland", 1)], 17, 50),
        new("spirit-guardians", 29, 145, [("Material_T5_Amethyst", 3), ("Material_T5_ChitinPowder", 2), ("Material_T3_ShroudAdhesive", 10)], 30, 180),
        new("warding-circle", 31, 120, [("Material_T5_Amethyst", 2), ("Material_T5_Obsidian", 2), ("Material_T3_ShroudAdhesive", 4)], 33, 140),
        new("greater-invisibility", 37, 115, [("Material_T6_Gold_Bar", 1), ("Material_T6_Aquamarine_Dust", 2), ("Material_T6_Green_Vitriol_Dust", 1)], 38, 135),
        // healing
        new("healing-word", 13, 30, [("Material_T1_Bonemeal", 3), ("Material_T2_Amber", 2), ("Material_T2_Glow_Dust", 1)], 15, 36),
        new("bless", 14, 44, [("Material_T2_Amber", 3), ("Material_T2_Glow_Dust", 1), ("Material_T2_CorruptedBoarTusk", 1)], 15, 52),
        new("healing-grove", 23, 60, [("Material_T4_Lapislazuli", 4), ("Material_T4_Nitrate", 3), ("Material_T4_FellMist", 1)], 27, 72),
        new("resurrection", 25, 60, [("Material_T4_Lapislazuli", 3), ("Material_T4_FellMist", 2), ("Material_T4_Sulfur", 1)], 27, 75),
        new("mass-healing-word", 29, 68, [("Material_T5_Amethyst", 2), ("Material_T5_ChitinPowder", 2), ("Material_T3_ShroudAdhesive", 6)], 30, 78),
        new("mass-cure-wounds", 37, 95, [("Material_T6_Gold_Bar", 1), ("Material_T6_Green_Vitriol_Dust", 1), ("Material_T6_Aquamarine_Dust", 2)], 38, 110),
        // martial
        new("hunters-mark", 14, 30, [("Material_T2_Amber", 2), ("Material_T2_CorruptedBoarTusk", 2), ("Material_T2_Glow_Dust", 1)], 15, 35),
        new("searing-strike", 16, 48, [("Material_T3_Bronze_Bar", 1), ("Material_T3_Fossilized_Bone_Dust", 2), ("Material_T3_Ammoniak_Gland", 1)], 17, 56),
        new("thunder-strike", 17, 44, [("Material_T3_Bronze_Bar", 1), ("Material_T3_Fossilized_Bone_Dust", 2), ("Material_T3_Ammoniak_Gland", 1)], 17, 52),
    ];

    /// <summary>The statuses the spells own (each is a game buff), by block name.</summary>
    private static readonly string[] Statuses =
    [
        "mage-armor-ward", "mage-armor-bulwark-shield",
        "elemental-ward-resist", "elemental-ward-siphon-shield",
        "greater-invisibility-veil", "greater-invisibility-ambush-edge",
        "spirit-guardians-aura", "spirit-guardians-slow", "spirit-guardians-ward", "spirit-guardians-grace-aura",
        "lesser-restoration-purity-ward", "warding-circle-ward",
        "bless-blessing", "bless-fortune-edge",
        "healing-word-safeguard-shield", "mass-healing-word-quickening-haste", "resurrection-second-wind",
        "hunters-mark-mark",
        "searing-strike-ready", "searing-strike-burn", "searing-strike-spread-ready",
        "thunder-strike-ready", "thunder-strike-arc-ready",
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
            Assert.Equal((double)spell.Mana, data.Get("impactValues.ManaCost").Number, $"{spell.Name}: actual mana");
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

    // ---- the blocks as the typed model reads them ---------------------------------------------------------------------

    private static T Model<T>(string name) where T : class, IBlock =>
        Assert.NotNull((Blocks.Find(name, Mod) as BlockHandle<T>)?.Block, $"{name}: the {typeof(T).Name}");

    private static EffectBlock FirstEffect(IReadOnlyList<EffectRef> effects, string what) =>
        Assert.NotNull(effects.FirstOrDefault()?.Inline, $"{what}: its first effect");

    [KilnTest]
    public void The_wards_looks_ride_on_their_holder()
    {
        var looks = CharacterEffects.Looks;
        Assert.Equal(15, looks.Select(l => l.Status).Distinct().Count(), "one binding per body effect");
        foreach (var look in looks)
        {
            var status = Model<StatusBlock>(look.Status);
            Assert.Null(status.Vfx, $"{look.Status}: do not double the explicit attachment");
            Assert.Equal(look.Pool, status.Absorbs != null, $"{look.Status}: worn only while protection remains");
            Assert.NotNull(Blocks.Find(look.Fx, Mod), $"{look.Status}: visual registered");
        }
        Assert.Null(Model<StatusBlock>("hold-person-held").Vfx, "the chains are the look's (looks/show.json), not the status's");
        foreach (var (spell, ground, flash) in new (string, string?, string?)[]
                 {
                     ("mage-armor", "kit-sigil", null), ("elemental-ward", null, null), ("false-life", null, "kit-hit-shroud"),
                     ("armor-of-agathys", "kit-ground-frost", null),
                 })
        {
            var delivery = (SelfBlock)Model<SpellBlock>(spell).Delivery;
            Assert.Equal(ground, delivery.Vfx?.Name, $"{spell}: what shows on the ground as it is cast");
            Assert.Equal(flash, FirstEffect(delivery.Effects, spell).Vfx?.Name, $"{spell}: a flash as it goes on");
        }
    }

    [KilnTest]
    public void Hold_Person_binds_the_target_and_its_chains_break_on_release()
    {
        var bonds = Model<VfxBlock>("hold-bonds");
        Assert.True(bonds.Particles is { Count: >= 3 } && bonds.Particles.All(p =>
            p.Shader != null && p.Lifetime?.Min >= HoldBindings.MaxSeconds && p.Rate == null));
        var held = Model<StatusBlock>("hold-person-held");
        Assert.True(held.OnExpire?.Any(r => r.Inline?.Vfx?.Name == "kit-hit-grit") == true, "the broken chain marks release");
        Assert.False(held.OnExpire?.Any(r => r.Inline?.Vfx?.Name == "hold-shatter") == true, "no crystal shatters: the bonds are iron now");
        Assert.True(held.OnApply?.Any(r => r.Inline?.Run is { } run && (run.FullName ?? run.Name).EndsWith("HoldPersonOn")) == true, "the binding appears as the hold starts");
        Assert.True(held.OnExpire?.Any(r => r.Inline?.Run is { } run && (run.FullName ?? run.Name).EndsWith("HoldPersonOff")) == true, "and comes down as it ends");
    }

    /// <summary>Lesser Restoration takes debuffs off by their kind (buff tags), not by a list of the game's buff ids, and so do the other
    /// cleanses of this mod; what it cleanses carries the tags: the game's own by their ids (<c>buff-tags.json</c>), this mod's own by the tag
    /// the block names.</summary>
    [KilnTest]
    public void Lesser_restoration_cleanses_by_tag_and_so_do_the_others()
    {
        var around = Assert.NotNull(Model<SpellBlock>("lesser-restoration").Delivery as AroundBlock, "Lesser Restoration is an area on the caster's side");
        Assert.Equal(AreaAffects.Friends, around.Affects, "it reaches friends");
        var effect = FirstEffect(around.Effects, "Lesser Restoration");
        var tags = Assert.NotNull(effect.Cleanses, "it cleanses by tag").Select(t => t.Name).OrderBy(n => n).ToArray();
        Assert.Equal("bleed,fire,frost,poison", string.Join(",", tags), "the four kinds");
        Assert.True(effect.Removes is null or { Count: 0 }, "no buff id is listed by hand any more");
        // what this mod makes that the spell must take off: the burn and the slow
        Assert.True(Model<StatusBlock>("searing-strike-burn").Tags?.Contains(BuffTag.Fire) == true, "the burn is a fire debuff");
        Assert.True(Model<StatusBlock>("spirit-guardians-slow").Tags?.Contains(BuffTag.Slow) == true, "the guardians' slow is a slow");

        var cure = Assert.NotNull(Model<SpellBlock>("mass-cure-wounds").Delivery as AroundBlock, "Mass Cure Wounds is an area");
        var cureEffect = FirstEffect(cure.Effects, "Mass Cure Wounds");
        Assert.True(cureEffect.Cleanses?.Contains(BuffTag.Bleed) == true, "Mass Cure Wounds stops bleeding by tag");
        Assert.True(cureEffect.Removes is null or { Count: 0 }, "and lists no buff id");
    }

    /// <summary>Bless (0.3.0): 10% more melee, ranged and magic damage, and 20% less physical, magical and poison damage taken (10% before).</summary>
    [KilnTest]
    public void Bless_gives_ten_percent_more_damage_and_twenty_percent_less_damage_taken()
    {
        var bless = Model<StatusBlock>("bless-blessing");
        foreach (var stat in new[] { Stat.MeleeDamage, Stat.RangedDamage, Stat.MagicDamage })
            Assert.InRange(bless.Modifies[stat], 0.0999, 0.1001, $"{stat}: 10% more");
        foreach (var stat in new[] { Stat.ResistPhysical, Stat.ResistMagical, Stat.ResistPoison })
            Assert.InRange(bless.Modifies[stat], 0.1999, 0.2001, $"{stat}: 20% less taken");
    }

    /// <summary>The two Strikes run their hits themselves, with no C#: since 0.3.0 every melee or ranged hit for 12 s (no hit count, nothing
    /// used up), with less on each hit than the old single hit, and a quick 0.5 s cast. Their Eternals' second statuses are the same trigger.</summary>
    [KilnTest]
    public void Strikes_are_every_melee_or_ranged_hit_for_twelve_seconds()
    {
        foreach (var name in new[] { "searing-strike-ready", "thunder-strike-ready", "searing-strike-spread-ready", "thunder-strike-arc-ready" })
        {
            var status = Model<StatusBlock>(name);
            var hit = Assert.NotNull(status.OnHitDealt, $"{name}: runs on the hits it deals");
            Assert.Null(hit.Hits, $"{name}: every hit, not a count");
            Assert.True(!hit.Consume, $"{name}: no hit uses it up");
            Assert.InRange(status.Seconds, 11.999, 12.001, $"{name}: 12 seconds");
            Assert.Equal(AttackCategories.Melee | AttackCategories.Ranged, hit.Attacks, $"{name}: melee and ranged hits only, never a spell");
            Assert.True(hit.Effects.Count > 0, $"{name}: something happens on the hit");
        }
        foreach (var name in new[] { "searing-strike", "thunder-strike" })
            Assert.InRange(Model<SpellBlock>(name).Cast.ChargeSeconds ?? 0, 0.499, 0.501, $"{name}: a 0.5 s cast");
        Assert.True(Blocks.Find("thunder-strike-shock", Mod) is null, "the shock status the old code applied is gone");
        var burn = FirstEffect(Model<StatusBlock>("searing-strike-ready").OnHitDealt!.Effects, "Searing Strike's hit");
        Assert.True(burn.Applies is not null, "Searing Strike's hit sets the target burning");
        Assert.Equal(10f, Assert.NotNull(burn.Damage, "and adds its fire").Fire, "10 fire a hit");
        var burning = Model<StatusBlock>("searing-strike-burn");
        Assert.InRange(burning.Seconds, 4.499, 4.501, "the burn: four ticks");
        Assert.Equal(4f, FirstEffect(burning.OnTick!, "the burn's tick").Damage?.Fire ?? 0, "4 fire a second");
        var thunder = FirstEffect(Model<StatusBlock>("thunder-strike-ready").OnHitDealt!.Effects, "Thunder Strike's hit");
        Assert.Equal(15f, Assert.NotNull(thunder.Damage, "Thunder Strike's hit adds lightning").Lightning, "15 lightning a hit");
        Assert.Equal(Knockback.Small, thunder.Knockback, "a small push on every hit, not the old big throw");
    }

    /// <summary>Healing Word heals one: the ally in front, or the caster when there is none. Not both, as the first version did.</summary>
    [KilnTest]
    public void Healing_word_heals_the_ally_in_front_or_else_the_caster()
    {
        var spell = Model<SpellBlock>("healing-word");
        var chain = Assert.NotNull(spell.Delivery as ChainBlock, "Healing Word is a chain");
        Assert.Equal(DeliveryTargets.AllyOrSelf, chain.Targets ?? DeliveryTargets.Enemy, "ally in front, or the caster");
        Assert.Equal(0, chain.Jumps, "it does not jump on");
        Assert.Equal(60, FirstEffect(chain.Effects, "Healing Word").Heal ?? 0, "60 health");
        Assert.True(spell.OnCast is null or { Count: 0 }, "nothing extra heals the caster: it is one heal");
        var safeguard = Assert.NotNull(Model<AbilityBlock>("healing-word-safeguard-cast").Delivery as ChainBlock, "its signature finds the same one");
        Assert.Equal(DeliveryTargets.AllyOrSelf, safeguard.Targets ?? DeliveryTargets.Enemy, "the shield goes on whoever was healed");
    }

    /// <summary>Greater Invisibility lasts six seconds, as its text says (it was ten), the veil and what hangs on it.</summary>
    [KilnTest]
    public void Greater_invisibility_lasts_six_seconds()
    {
        Assert.Equal(6.0, Model<StatusBlock>("greater-invisibility-veil").Seconds, "the veil's seconds");
        Assert.True(Model<SpellBlock>("greater-invisibility").Description?.Contains("six seconds", StringComparison.OrdinalIgnoreCase) == true, "the text says six seconds");
        Assert.True(Model<StatusBlock>("greater-invisibility-ambush-edge").Seconds <= 6.0, "the Eternal's ambush ends with the veil");
        var block = Assert.NotNull(Blocks.Find("greater-invisibility-veil", Mod), "the veil's block");
        var buff = Assert.NotNull(Content.Buffs.Get(block.GameName), "the veil's buff");
        Assert.Equal(6.0, buff.Get("defaultLifeTime").Number, "the game's buff lasts six seconds");
    }

    // ---- the Eternal twins ----------------------------------------------------------------------------------------------

    /// <summary>Every spell has an Eternal twin: its own item (stack of one, Legendary, an item of its own that is never used up), of its own
    /// level and mana, with five enhancements (four stats and the signature, last), made at the Alchemist from twenty of the spell and more.</summary>
    [KilnTest]
    public void Every_spell_has_a_legendary_eternal_twin_that_is_never_used_up_with_five_enhancements()
    {
        foreach (var spell in Spells)
        {
            var handle = Assert.NotNull(Blocks.Find(spell.Name, Mod) as SpellHandle, $"{spell.Name}: the spell handle");
            var twin = Assert.NotNull(handle.Eternal, $"{spell.Name}: its eternal twin");
            Assert.Equal(G(spell.Name) + "-eternal", twin.GameName, $"{spell.Name}: the twin's item");
            var data = Assert.NotNull(Content.ItemData.Get(twin.GameName), $"{spell.Name}: the twin's data");
            Assert.Equal(1.0, data.Get("maxStackSize").Number, $"{spell.Name}: a stack of one");
            Assert.Equal("Legendary", data.Get("rarity").Name, $"{spell.Name}: rarity");
            Assert.True((data.Get("flags").Name ?? "").Contains("HasPIDE", StringComparison.Ordinal), $"{spell.Name}: an item of its own, never used up ({data.Get("flags").Name})");
            Assert.Equal((double)spell.EternalLevel, data.Get("itemLevelRange.minLevel").Number, $"{spell.Name}: the twin's level");
            Assert.True(spell.EternalLevel >= spell.Level, $"{spell.Name}: the twin is not below the spell's level");
            Assert.Equal((double)spell.EternalMana, data.Get("impactValues.ManaCost").Number, $"{spell.Name}: the twin's actual mana");
            Assert.Equal((double)spell.EternalMana, data.Get("uiValues[0].value").Number, $"{spell.Name}: the twin's mana");
            Assert.True(spell.EternalMana >= spell.Mana, $"{spell.Name}: Eternal price before perks");
            var perks = Enumerable.Range(0, 5).Select(i => data.Get($"perkReferences[{i}]").Guid).ToArray();
            Assert.True(perks.All(p => p != Guid.Empty), $"{spell.Name}: five enhancements, none empty: {string.Join(", ", perks)}");
            Assert.Equal(5, perks.Distinct().Count(), $"{spell.Name}: five different enhancements");
            var signature = SupportSpells.Signatures.Single(x => x.Spell == spell.Name);
            Assert.Equal(Assert.NotNull(Blocks.Find(signature.Perk, Mod), $"{spell.Name}: its signature perk").Guid, perks[4], $"{spell.Name}: the signature is the last enhancement");

            var recipe = Assert.NotNull(Content.Recipes.Get(twin.GameName + ".recipe"), $"{spell.Name}: the twin's recipe");
            Assert.Equal(Alchemist, recipe.Get("workshopId").Integer, $"{spell.Name}: made at the Alchemist");
            Assert.True(recipe.Inputs.Contains(RecipeStack.Of(G(spell.Name), 20)), $"{spell.Name}: twenty of the spell");
            Assert.True(recipe.Inputs.Count > 1, $"{spell.Name}: and rare materials besides");
            Assert.Equal(1, recipe.Outputs.Count, $"{spell.Name}: one product");
            Assert.Equal(RecipeStack.Of(twin.GameName, 1), recipe.Outputs[0], $"{spell.Name}: one Eternal");
        }
    }

    /// <summary>The signatures: each Eternal's fifth enhancement is a perk block of the spell that grants the attribute its number, and its
    /// ability exists; the attribute is the one the blocks name (by its GUID: the lint schema takes no key of the form mod:name).</summary>
    [KilnTest]
    public void The_signature_perks_grant_the_attribute_the_code_reads_and_every_signature_has_its_ability()
    {
        Assert.Equal(Spells.Length + 1, SupportSpells.Signatures.Count, "one signature for each spell, and Sunburst's Healing Light (0.3.0)");
        Assert.Equal(SupportSpells.Signatures.Count, SupportSpells.Signatures.Select(s => s.Code).Distinct().Count(), "no two signatures share a number");
        var attribute = Assert.NotNull(Attributes.FindMod(SupportSpells.SignatureKey), "the mod attribute is defined (SupportSpells.Register)");
        Assert.Equal(SupportSpells.SignatureGuid, attribute.Guid, "the GUID the blocks name is the attribute's");
        foreach (var sig in SupportSpells.Signatures)
        {
            Assert.True(Spells.Any(s => s.Name == sig.Spell) || sig.Spell == "sunburst", $"{sig.Spell} is one of the spells");
            var perk = Model<PerkBlock>(sig.Perk);
            Assert.True(perk.Modifies.Any(m => m.Key.Attribute == SupportSpells.SignatureGuid && Math.Abs(m.Value - sig.Code) < 1e-9), $"{sig.Perk}: grants the attribute {sig.Code}");
            Assert.True(!string.IsNullOrWhiteSpace(perk.Description), $"{sig.Perk}: tells players what it does");
            // without its own value the tooltip would show the code (a share: "+800%") in front of the perk's name
            Assert.True(!string.IsNullOrWhiteSpace(perk.Value), $"{sig.Perk}: a tooltip number of its own, not the code");
            if (sig.Ability != null)
                Assert.NotNull(Blocks.Find(sig.Ability, Mod) as BlockHandle<AbilityBlock>, $"{sig.Perk}: its ability {sig.Ability}");
        }
        Assert.Equal(SupportSpells.QuarryStamina.ToString(), Model<PerkBlock>("hunters-mark-quarry").Value, "Quarry's number is the code's");
        // the code's test: only exactly the spell's number is in force; none, another's, or two Eternals' at once is not
        Assert.True(SupportSpells.InForce(5, 5), "the number of the spell is in force");
        Assert.True(!SupportSpells.InForce(0, 5), "no attribute: no signature");
        Assert.True(!SupportSpells.InForce(6, 5) && !SupportSpells.InForce(1 + 5, 5), "another's number, or two at once: no signature");
    }

    /// <summary>The shields refill on a recast (refreshes false: a second cast never adds a second pool; Warding Circle's at each pulse), and Siphon's heal is a heal for the
    /// holder: no damage, so it can't feed a shield or another Siphon.</summary>
    [KilnTest]
    public void Shields_refill_on_a_recast_and_siphon_only_heals_its_holder()
    {
        foreach (var (name, amount) in new[] { ("mage-armor-bulwark-shield", 50), ("elemental-ward-siphon-shield", 60), ("healing-word-safeguard-shield", 40),
            ("warding-circle-ward", 80) })
        {
            var status = Model<StatusBlock>(name);
            Assert.True(!status.Refreshes, $"{name}: a recast refills the pool");
            Assert.Equal(amount, Assert.NotNull(status.Absorbs, $"{name}: a shield").Amount, $"{name}: soaks {amount}");
        }
        var siphon = Assert.NotNull(Model<StatusBlock>("elemental-ward-siphon-shield").Absorbs?.OnAbsorb, "Siphon heals on a soaked hit");
        var heal = FirstEffect(siphon, "Siphon's heal");
        Assert.Equal(EffectOn.Caster, heal.On, "on the holder (the caster of onAbsorb)");
        Assert.Equal(6, heal.Heal ?? 0, "6 health");
        Assert.True(heal.Damage is null && heal.Area is null && heal.Applies is null, "and nothing else: no hit to loop on");
    }

    /// <summary>Eternal Thunder Strike's arc hits every foe within 5 m of the target, the target too, for 25: the hit's own lightning is Kiln's,
    /// which no "ready" status counts, so the arc can't set itself off again; Spreading Flame the same.</summary>
    [KilnTest]
    public void The_arc_and_the_spread_cannot_set_themselves_off()
    {
        foreach (var name in new[] { "thunder-strike-arc-ready", "searing-strike-spread-ready", "thunder-strike-ready", "searing-strike-ready" })
            Assert.True(!Model<StatusBlock>(name).OnHitDealt!.CountKilnHits, $"{name}: Kiln's own hits do not count");
        var area = Assert.NotNull(FirstEffect(Model<StatusBlock>("thunder-strike-arc-ready").OnHitDealt!.Effects, "the arc").Area, "the arc is an area");
        Assert.Equal(5f, area.Radius, "5 m");
        Assert.Equal(AreaAffects.Enemies, area.Affects, "foes only");
        var arc = Assert.NotNull(FirstEffect(area.Effects, "the arc's hit").Damage, "the arc deals damage");
        Assert.Equal(8f, arc.Lightning, "8 lightning");
        Assert.Equal(8f, arc.Total, "and nothing else");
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

    /// <summary>The live check of a signature, with a player in the game (skipped with nobody): Mage Armor's signature ability, the one an
    /// Eternal casts with the spell, puts the shield of 50 on the player, and the shield is counted by Kiln; the shield comes off. What the
    /// Eternal's perk does in a staff (the attribute, the cast) is for a client.</summary>
    [KilnTest(TimeoutSeconds = 30)]
    public async Task The_mage_armor_signature_puts_a_shield_of_fifty_on_a_player(TestContext t)
    {
        var player = Players.All.FirstOrDefault();
        if (player == null) { Assert.Skip("no player in the game"); return; }
        var shield = Assert.NotNull(Blocks.Find("mage-armor-bulwark-shield", Mod), "the shield's block");
        try
        {
            var cast = Abilities.Cast(player.Entity, $"{Mod}:mage-armor-bulwark-cast");
            Assert.True(cast.Ok, $"the signature ability casts: {cast.Reason}");
            await t.Ticks(5);
            Assert.True(Abilities.BuffsOf(player.Entity).Any(b => b.Id == shield.Id), "the shield is among the player's buffs");
            var hold = Blocks.StatusOn(player.Entity, shield);
            Assert.Equal(50, hold?.ShieldLeft ?? -1, "the shield soaks fifty");
        }
        finally
        {
            _ = await Abilities.RemoveBuff(player.Entity, shield.Guid);
        }
    }
}
