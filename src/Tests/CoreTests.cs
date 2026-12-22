// SPDX-License-Identifier: MIT
// Lab tests of the core spells: `kiln test more-spells`. They read back what content/core.json and blocks/core.json became in the running
// game's data: each copy of a game spell with its base, level, mana, power and damage kind; each Eternal's rarity, stack and five perks
// (Eternal Blink's too: the spell builder's twin); the recipes at the Alchemist; each beam's own cast and its beam tinted in the colour
// parameter Kiln's VFX catalog names; no Time in the Shroud row on any copy. Some run the C# directly: which hits Drain Life heals from and
// how much, which hits burn, slow or freeze, what is kept per entity dropped on death or leave, the jump's reach, which jump spell (Blink,
// Dimension Door, or an eternal of either) was cast, what a failed one gives back, and that the ringed spot is the one the jump uses. One puts the frost slow and the freeze on a player in the game (skipped with nobody): the
// freeze is a stun. They cannot see a beam's colour on screen, a cast or a teleport.
using System;
using System.Linq;
using System.Threading.Tasks;
using Kiln;
using Kiln.Testing;
using Assert = Kiln.Testing.Assert;

namespace MoreSpells;

public sealed class CoreTests
{
    private const string Mod = "more-spells";
    private const long Alchemist = 0xc86873f9L;
    private static string G(string name) => $"{Mod}.{name}";

    // These cast a status, a summon or a separate ability. None has a direct item hit.
    // In particular the default Eternal item must not contribute a Fireball's damage.
    [KilnTest]
    public void Spells_without_an_item_hit_have_no_inherited_fire_power()
    {
        string[] spells =
        [
            "armor-of-agathys", "bless", "blink", "conjure-animals", "dimension-door", "elemental-ward",
            "faerie-fire", "false-life", "feather-fall", "fly", "goodberry", "greater-invisibility",
            "gust-of-wind", "haste", "healing-grove", "healing-word", "hold-person", "hunters-mark",
            "lesser-restoration", "light", "longstrider", "mage-armor", "mass-cure-wounds", "mass-healing-word",
            "meteor-swarm", "searing-strike", "shape-earth", "slow", "spirit-guardians", "spiritual-weapon", "sunburst",
            "thunder-strike", "web", "word-of-recall"
        ];
        foreach (var spell in spells)
        foreach (var name in new[] { spell, spell + "-eternal" })
        {
            var data = Assert.NotNull(Content.ItemData.Get(G(name)), $"{name}: item data");
            Assert.Equal(0.0, data.Get("damageSetup.distribution.magicalFireDamage").Number, $"{name}: inherited fire");
            int level = (int)data.Get("itemLevelRange.minLevel").Number;
            int power = (int)((int)(10 * 0.15f * level + 10) * (float)data.Get("damageSetup.dmgMod").Number *
                              (float)data.Get("damageSetup.speedMod").Number);
            Assert.Equal(0, power, $"{name}: inherited item power");
        }
    }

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

    private static readonly string[] SignaturePerks = ["fire-breath-wildfire", "ice-beam-shatter", "meteor-aftershock", "drain-life-soul-harvest", "blink-eternal-slipstream"];

    /// <summary>Each beam spell's own cast and beam (content/core.json) and the beam's colour (RGBA8, red in the low byte).</summary>
    private static readonly (string Spell, Guid Cast, Guid Beam, uint Colour)[] Beams =
    [
        ("fire-breath", Guid.Parse("39989d48-d31c-5f24-a136-801e584ecc5d"), Guid.Parse("1b9ad88d-5295-578a-bc7e-43df4887c396"), 0xff1464ffu),
        ("ice-beam", Guid.Parse("748bc3b8-85ae-595e-a4c6-6b49c9ba8427"), Guid.Parse("f17af85e-c728-5faf-976c-52487056d201"), 0xffffd278u),
        ("drain-life", Guid.Parse("84413633-6cc2-56ca-9075-b07433605574"), Guid.Parse("83709a71-4049-56ba-9245-8499314d1d57"), 0xff140ab4u),
    ];
    /// <summary>The game's follow beam the copies start from.</summary>
    private const string GameBeam = "Attack_Player_ShroudBeam_Follow";
    /// <summary>The game's beam VFX (the one Attack_Player_ShroudBeam_Follow carries).</summary>
    private static readonly Guid BeamVfx = Guid.Parse("f1e95f07-8e76-48b4-9d5c-a380da64b2ff");

    [KilnTest]
    public void Blink_remembers_only_a_checked_ground_ring()
    {
        var chest = new WorldPosition(0, 1.5, 0);
        var camera = new PlayerAim(new(0, 1.5, -4), System.Numerics.Vector3.UnitZ,
            System.Numerics.Quaternion.Identity, 4, 1, default);
        var enemy = new AimTarget(new(0, 0, 4), AimTargetKind.Entity, 4, camera, chest);
        var floor = new AimTarget(new(0, 0, 18), AimTargetKind.Surface, 18, camera, chest);
        var ring = floor with { Kind = AimTargetKind.Reticle };
        Assert.Equal<WorldPosition?>(ring.Position, GroundAim.Marker(ring));
        Assert.Null(GroundAim.Marker(enemy), "a creature cannot become the saved marker");
        Assert.Null(GroundAim.Marker(floor), "a projected point is rechecked on release");
        Assert.Null(GroundAim.Marker(null), "a lost cursor must clear the previous marker");
        foreach (var jump in CoreSpells.Jumps)
        {
            Assert.True(GroundAim.Accepts(ring.Kind, jump.NeedsSurface));
            Assert.True(!GroundAim.Accepts(enemy.Kind, jump.NeedsSurface));
            Assert.True(!GroundAim.Accepts(AimTargetKind.Air, jump.NeedsSurface));
        }
        Assert.True(!GroundAim.Accepts(AimTargetKind.Ground, CoreSpells.DoorJump.NeedsSurface));
    }

    [KilnTest]
    public void The_core_blocks_loaded_with_no_errors()
    {
        var report = Blocks.Report().GetValueOrDefault(Mod);
        Assert.True(report.Errors is { Count: 0 }, $"block errors: [{string.Join(" | ", report.Errors ?? [])}]");
        foreach (var name in SignaturePerks.Append("blink").Append(CoreSpells.FreezeStatus).Append("blink-eternal-slipstream-haste"))
            Assert.NotNull(Blocks.Find(name, Mod), $"block {name}");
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

    /// <summary>The game's Shroud Beam and Shroud Meteor show a Time in the Shroud row of -240 s (config 0xbc3567e0; Kiln: no program
    /// applies it to the player); none of these copies shows one.</summary>
    [KilnTest]
    public void No_copy_shows_a_Time_in_the_Shroud_row()
    {
        var game = Assert.NotNull(Content.ItemData.Get("Ammo_T5_Spell_Fog_Beam_Channel_lvl30"), "Shroud Beam");
        Assert.True(game.Get("impactValues.0xbc3567e0").Number < 0, "the game's Shroud Beam has the row the copies take off");
        foreach (var copy in Copies)
        {
            var data = Assert.NotNull(Content.ItemData.Get(G(copy.Name)), $"{copy.Name}: the item's data");
            Assert.Equal(0.0, data.Get("impactValues.0xbc3567e0").Number, $"{copy.Name}: time in the Shroud");
        }
    }

    // The actor checks the sequence first and falls back to the item, even on a miss.
    [KilnTest]
    public void No_copy_can_give_the_caster_Shroud_Fatigue()
    {
        const string apply = "events[ApplyBuffEvent#0].buffTypeOverride";
        const string fallback = "equipment.appliedBuff";
        const string cast = "sequences[0].sequence";
        var fatigue = Guid.Parse("366d398b-14b8-4f36-b5db-2d8d9dec8d4a");
        foreach (var name in new[] { "Attack_Player_Staff_Overlay_Channel_ShroudBeam", "Attack_Player_Staff_FixedAnim_Meteor_AOE" })
            Assert.Equal(fatigue, Assert.NotNull(Content.Sequences.Get(name), name).Get(apply).Guid, $"{name}: vanilla cast preserved");
        var meteor = Assert.NotNull(Content.ItemData.Get("Ammo_T4_Spell_Fog_Meteor_lvl27"));
        Assert.Equal(fatigue, meteor.Get(fallback).Guid, "vanilla Meteor keeps the fallback too");

        foreach (var copy in Copies)
        {
            var item = Assert.NotNull(Content.ItemData.Get(G(copy.Name)), copy.Name);
            var name = G(copy.Name.Replace("-eternal", "")) + ".cast";
            var sequence = Assert.NotNull(Content.Sequences.Get(name), name);
            Assert.Equal(sequence.Guid, item.Get(cast).Guid, $"{copy.Name}: private cast");
            Assert.Equal(Guid.Empty, sequence.Get(apply).Guid, $"{name}: no caster buff override");
            Assert.Equal(Guid.Empty, item.Get(fallback).Guid, $"{copy.Name}: no item fallback");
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
    public void Blink_and_Eternal_Blink_are_spells_of_their_level_and_mana()
    {
        foreach (var (name, level, mana) in new[] { ("blink", 16, 44), ("blink-eternal", 38, 56) })
        {
            var data = Assert.NotNull(Content.ItemData.Get(G(name)), $"{name}: the item's data");
            Assert.Equal((double)level, data.Get("itemLevelRange.minLevel").Number, $"{name}: level");
            Assert.Equal((double)mana, data.Get("impactValues.ManaCost").Number, $"{name}: mana");
            Assert.Equal(name == "blink" ? CoreSpells.BlinkRange : CoreSpells.BlinkEternalRange,
                data.Get("equipment.maxDistance").Number, $"{name}: cursor matches the reach");
        }
    }

    /// <summary>Eternal Blink is the spell builder's eternal twin of Blink: an item of its own like the game's Eternals, Legendary, one per
    /// stack, with four of the game's perks and Slipstream last.</summary>
    [KilnTest]
    public void Eternal_Blink_is_one_Legendary_item_with_five_perks_and_Slipstream_last()
    {
        var blink = Assert.NotNull(Blocks.Find("blink", Mod) as SpellHandle, "Blink's block is a spell");
        var twin = Assert.NotNull(blink.Eternal, "Blink has an eternal twin");
        Assert.Equal(G("blink-eternal"), twin.GameName, "the twin's item");
        Assert.Equal("Eternal Blink", twin.DisplayName, "the twin's name");
        var data = Assert.NotNull(Content.ItemData.Get(twin.GameName), "Eternal Blink's data");
        Assert.Equal(1.0, data.Get("maxStackSize").Number, "one per stack");
        Assert.Equal("Legendary", data.Get("rarity").Name, "rarity");
        Assert.True((data.Get("flags").Name ?? "").Contains("HasPIDE"), $"an item entity of its own, as the game's Eternals ({data.Get("flags").Name})");
        Guid[] game = [ManaCost5, ChargeTime10, ManaCost5, ManaCost10];
        for (var i = 0; i < 4; i++) Assert.Equal(game[i], data.Get($"perkReferences[{i}]").Guid, $"perk {i}");
        var slipstream = Assert.NotNull(Blocks.Find("blink-eternal-slipstream", Mod), "Slipstream's block");
        Assert.Equal(slipstream.Guid, data.Get("perkReferences[4]").Guid, "the signature perk last");
    }

    /// <summary>Every zone spell and its eternal twin is held where it is cast, by the cast itself: More Spells writes nothing to their items (a
    /// launch speed there cost every one of them its ground ring in 0.3.1-vfx.7).</summary>
    [KilnTest]
    public void Zones_are_held_by_the_cast_and_not_by_their_items()
    {
        foreach (var block in CoreSpells.Zones)
        {
            var spell = Assert.NotNull(Blocks.Find(block, Mod) as SpellHandle, $"{block}'s block is a spell");
            Assert.True(CoreSpells.IsZone(new ItemId(spell.Id)), $"{block} is held");
            if (spell.Eternal is { } twin) Assert.True(CoreSpells.IsZone(new ItemId(twin.Id)), $"{block}'s twin is held");
        }
        Assert.False(CoreSpells.IsZone(new ItemId(Assert.NotNull(Blocks.Find("blink", Mod), "Blink").Id)), "Blink is no zone");
        Assert.False(CoreSpells.IsZone(ItemId.None), "no item is no zone");
    }

    /// <summary>The jump's blocks resolve: Blink, Dimension Door and their twins are the four items the jump tells apart (their reach and
    /// whether a charge comes back, and which one), and a release is counted once, only just after it.</summary>
    [KilnTest]
    public void The_jump_tells_Blink_Dimension_Door_and_their_eternals_apart()
    {
        foreach (var (block, jump) in new[] { ("blink", CoreSpells.BlinkJump), ("dimension-door", CoreSpells.DoorJump) })
        {
            var spell = Assert.NotNull(Blocks.Find(block, Mod) as SpellHandle, $"{block}'s block is a spell");
            var twin = Assert.NotNull(spell.Eternal, $"{block} has an eternal twin");
            Assert.True(CoreSpells.JumpOf(new ItemId(spell.Id)) is { Eternal: false } a && a.Spell == jump, $"{block} is the ammo one");
            Assert.True(CoreSpells.JumpOf(new ItemId(twin.Id)) is { Eternal: true } e && e.Spell == jump, $"{block}'s twin is the eternal one");
        }
        Assert.Null(CoreSpells.JumpOf(new ItemId(Assert.NotNull(Content.Items.Get(G("meteor")), "Meteor").Id)), "another spell does not jump");
        Assert.Null(CoreSpells.JumpOf(ItemId.None), "no item does not jump");

        var caster = new EntityId(0x7fff_ffe2u);
        CoreSpells.NoteJumpCast(caster, CoreSpells.DoorJump, true, 10_000);
        var cast = CoreSpells.TakeJumpCast(caster, 10_100);
        Assert.True(cast is { Eternal: true } c && c.Spell == CoreSpells.DoorJump, "the jump finds the release just before it");
        Assert.Null(CoreSpells.TakeJumpCast(caster, 10_200), "and only once");
        CoreSpells.NoteJumpCast(caster, CoreSpells.BlinkJump, false, 10_000);
        Assert.Null(CoreSpells.TakeJumpCast(caster, 20_000), "a release long before is no record of this jump");
        Assert.True(CoreSpells.BlinkEternalRange > CoreSpells.BlinkRange, "Eternal Blink reaches farther");
        CoreSpells.Forget(caster);
    }

    /// <summary>Each cast's row of the jump table: its reach, and a charge back only for an ammo spell known from its release, of that
    /// spell. Dimension Door reaches 120 m in both versions and needs a surface its view meets; with no records the jump is Blink's short
    /// one and gives nothing back.</summary>
    [KilnTest]
    public void Each_jump_has_its_own_reach_and_gives_back_only_its_own_ammo()
    {
        Assert.InRange(CoreSpells.DoorRange, 119.999, 120.001, "Dimension Door: 120 m");
        Assert.True(CoreSpells.DoorJump.NeedsSurface && !CoreSpells.BlinkJump.NeedsSurface, "only Dimension Door refuses a cast at the sky");

        var (spell, range, refund) = CoreSpells.Resolve((CoreSpells.DoorJump, false), null);
        Assert.True(spell == CoreSpells.DoorJump && range == CoreSpells.DoorRange && refund == "dimension-door", "Dimension Door: 120 m, its own charge back");
        (spell, range, refund) = CoreSpells.Resolve((CoreSpells.DoorJump, true), null);
        Assert.True(range == CoreSpells.DoorRange && refund == null, "Eternal Dimension Door: 120 m, nothing back");
        (spell, range, refund) = CoreSpells.Resolve((CoreSpells.BlinkJump, false), null);
        Assert.True(range == CoreSpells.BlinkRange && refund == "blink", "Blink: 25 m, a Blink back");
        (spell, range, refund) = CoreSpells.Resolve((CoreSpells.BlinkJump, true), null);
        Assert.True(range == CoreSpells.BlinkEternalRange && refund == null, "Eternal Blink: 35 m, nothing back");
        (spell, range, refund) = CoreSpells.Resolve(null, (CoreSpells.DoorJump, true, null));
        Assert.True(spell == CoreSpells.DoorJump && range == CoreSpells.DoorRange && refund == null, "no release record: the start says which, nothing back");
        (spell, range, refund) = CoreSpells.Resolve(null, null);
        Assert.True(spell == CoreSpells.BlinkJump && range == CoreSpells.BlinkRange && refund == null, "no records: Blink's short reach, nothing back");

        Assert.True(CoreSpells.RingRelay(CoreSpells.DoorRange) > CoreSpells.DoorRange + CoreSpells.Slack, "a ring 120 m out is sent to the caster");
        Assert.True(CoreSpells.RingRelay(CoreSpells.BlinkRange) >= 120, "never less than the VFX relay's own default");
        var feet = new WorldPosition(0, 50, 0);
        var far = CoreSpells.ClampToReach(feet, new WorldPosition(0, 50, 300), CoreSpells.DoorRange);
        Assert.InRange(feet.DistanceTo(far), CoreSpells.DoorRange - 0.001, CoreSpells.DoorRange + 0.001, "a spot past 120 m is pulled back");
    }

    [KilnTest]
    public void Blink_does_not_lock_the_first_marker_while_charging()
    {
        var caster = new EntityId(0x7fff_ffa1u);
        var first = new WorldPosition(11, 20, 30);
        CoreSpells.NoteJumpStart(caster, CoreSpells.BlinkJump, true, first, 1000);
        CoreSpells.NoteJumpCast(caster, CoreSpells.BlinkJump, true, 2100);
        var cast = CoreSpells.TakeJumpCast(caster, 2101);
        Assert.Null(CoreSpells.TakeJumpStart(caster, cast, 2101)?.Floor,
            "a stale spot at charge start must never override the final cursor");
        CoreSpells.NoteJumpStart(caster, CoreSpells.BlinkJump, true, null, 3000);
        var last = new WorldPosition(32, 20, 30);
        CoreSpells.TrackBlink(caster, 3000, first, 3220);
        CoreSpells.TrackBlink(caster, 3000, last, 3700);
        CoreSpells.TrackBlink(caster, 1000, first, 3710); // a canceled cast
        CoreSpells.NoteJumpCast(caster, CoreSpells.BlinkJump, true, 3722);
        CoreSpells.TrackBlink(caster, 3000, first, 3730); // turning after release
        cast = CoreSpells.TakeJumpCast(caster, 3740);
        Assert.Equal<WorldPosition?>(last, CoreSpells.TakeJumpStart(caster, cast, 3740)?.Floor);
        CoreSpells.Forget(caster);
    }

    [KilnTest]
    public void Losing_a_marker_clears_Blink_but_leaves_Dimension_Door_fixed()
    {
        var caster = new EntityId(0x7fff_ffa2u);
        var first = new WorldPosition(11, 20, 30);
        foreach (var spell in new[] { CoreSpells.BlinkJump, CoreSpells.DoorJump })
        {
            CoreSpells.NoteJumpStart(caster, spell, false, first, 1000);
            CoreSpells.TrackBlink(caster, 1000, new WorldPosition(21, 20, 30), 1950);
            CoreSpells.TrackBlink(caster, 1000, null, 1980);
            CoreSpells.NoteJumpCast(caster, spell, false, 2000);
            var cast = CoreSpells.TakeJumpCast(caster, 2001);
            var start = CoreSpells.TakeJumpStart(caster, cast, 2001);
            Assert.True(start.HasValue);
            Assert.Equal<WorldPosition?>(spell == CoreSpells.DoorJump ? first : null, start!.Value.Floor);
        }
    }

    /// <summary>Jump records belong to exactly one spell, version and cast.</summary>
    [KilnTest]
    public void The_jump_lands_on_the_ringed_spot_of_its_own_cast()
    {
        var caster = new EntityId(0x7fff_ffe5u);
        var ringed = new WorldPosition(10, 20, 30);
        CoreSpells.Forget(caster);

        CoreSpells.NoteJumpStart(caster, CoreSpells.BlinkJump, false, ringed, 50_000);
        var start = CoreSpells.TakeJumpStart(caster, (CoreSpells.BlinkJump, false), 50_800);
        Assert.True(start.HasValue, "the jump finds its cast's start");
        Assert.Equal<WorldPosition?>(ringed, start!.Value.Floor, "and lands on the ringed spot");
        Assert.Null(CoreSpells.TakeJumpStart(caster, (CoreSpells.BlinkJump, false), 50_900), "only once");

        CoreSpells.NoteJumpStart(caster, CoreSpells.BlinkJump, false, null, 60_000);
        start = CoreSpells.TakeJumpStart(caster, (CoreSpells.BlinkJump, false), 60_500);
        Assert.True(start.HasValue, "a start with no spot is a record too");
        Assert.Null(start!.Value.Floor, "so the jump uses the aim at the cast's end");

        CoreSpells.NoteJumpStart(caster, CoreSpells.BlinkJump, true, ringed, 70_000);
        Assert.Null(CoreSpells.TakeJumpStart(caster, (CoreSpells.BlinkJump, false), 70_500), "an Eternal Blink's start is no spot for a Blink");
        CoreSpells.NoteJumpStart(caster, CoreSpells.BlinkJump, true, ringed, 70_000);
        Assert.Equal<bool?>(true, CoreSpells.TakeJumpStart(caster, null, 70_500)?.Eternal, "with no release record, the start says which Blink");

        CoreSpells.NoteJumpStart(caster, CoreSpells.DoorJump, false, ringed, 75_000);
        Assert.Null(CoreSpells.TakeJumpStart(caster, (CoreSpells.BlinkJump, false), 75_500), "a Dimension Door's start is no spot for a Blink");

        CoreSpells.NoteJumpStart(caster, CoreSpells.BlinkJump, false, ringed, 80_000);
        CoreSpells.NoteJumpStart(caster, CoreSpells.BlinkJump, false, new WorldPosition(1, 2, 3), 81_000);
        Assert.Equal<WorldPosition?>(new WorldPosition(1, 2, 3), CoreSpells.TakeJumpStart(caster, (CoreSpells.BlinkJump, false), 81_500)?.Floor, "the last start wins");

        CoreSpells.NoteJumpStart(caster, CoreSpells.BlinkJump, false, ringed, 90_000);
        Assert.Null(CoreSpells.TakeJumpStart(caster, (CoreSpells.BlinkJump, false), 90_000 + CoreSpells.SpotRecordMs + 1), "a start long before is no spot for this jump");
        CoreSpells.Forget(caster);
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

    /// <summary>Everything kept for an entity, as a caster or a foe, goes when it dies or leaves, so whoever gets that entity id next
    /// starts clean: the heal's fraction, the buff limiter, the Ice Beam runs, a Blink's release and its ringed spot.</summary>
    [KilnTest]
    public void What_is_kept_for_an_entity_goes_when_it_dies_or_leaves()
    {
        var caster = new EntityId(0x7fff_ffe1u);
        var foe = new EntityId(0x7fff_ff12u);
        CoreSpells.Forget(caster);
        CoreSpells.Forget(foe);
        Assert.Equal(0, CoreSpells.TakeHeal(caster, 2), "2 taken heals nothing yet");
        Assert.True(CoreSpells.Keeps(caster), "half a point is kept");
        CoreSpells.Forget(caster);
        Assert.True(!CoreSpells.Keeps(caster), "gone once they leave");
        Assert.Equal(0, CoreSpells.TakeHeal(caster, 2), "a new caster on that id starts from nothing");
        CoreSpells.Forget(caster);

        CoreSpells.NoteJumpCast(caster, CoreSpells.BlinkJump, false, 1_000);
        CoreSpells.NoteJumpStart(caster, CoreSpells.BlinkJump, false, new WorldPosition(1, 2, 3), 1_000);
        Assert.True(CoreSpells.TakeApply(foe, CoreSpells.Burning, 1_000), "the foe burns");
        Assert.True(!CoreSpells.FreezeHit(caster, foe, 1_000), "a first Ice Beam hit");
        Assert.True(CoreSpells.Keeps(caster) && CoreSpells.Keeps(foe), "both have something kept");
        CoreSpells.Forget(foe);   // the foe dies
        Assert.True(!CoreSpells.Keeps(foe), "nothing is kept for a dead foe");
        Assert.True(CoreSpells.TakeApply(foe, CoreSpells.Burning, 1_100), "a new creature on its id burns at once");
        CoreSpells.Forget(caster);   // the caster leaves
        Assert.True(!CoreSpells.Keeps(caster), "nothing is kept for a caster who left");
        Assert.Null(CoreSpells.TakeJumpCast(caster, 1_100), "no jump release");
        Assert.Null(CoreSpells.TakeJumpStart(caster, null, 1_100), "no ringed spot");
        CoreSpells.Forget(foe);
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

    /// <summary>Each beam spell (and its Eternal) casts its own copy of the game's channel, which places its own copy of the beam, tinted
    /// in the colour parameter Kiln's VFX catalog names for the beam VFX on this game data build (VfxCarried.Tint, not a fixed word): the
    /// catalog has one, the copies carry that VFX, and its words hold each spell's colour. The game's plain and Eternal Shroud Beam share
    /// one sequence, so the Eternals keep the game's cast with the copy. Skipped where Kiln has no VFX catalog for the game data build
    /// (the beams then keep the game's colour, with a log line).</summary>
    [KilnTest]
    public void Each_beam_spell_casts_its_own_beam_in_its_own_colour()
    {
        var layout = Vfx.Layout(VfxId.Of(BeamVfx));
        if (layout == null) { Assert.Skip($"no VFX catalog for this game data build: {Vfx.GameLayoutsSource}"); return; }
        var tint = Assert.NotNull(layout.TintParameter, "the beam VFX has a colour to tint");
        Assert.Equal(VfxParameterType.Color, tint.Type, "a colour");
        Assert.True(tint.Offset % 4 == 0 && tint.Offset >= 0 && tint.Offset < 64, $"one whole word of the 64-byte block (at {tint.Offset})");
        var colourWord = $"VfxParametersTemplateComponent.parameters.data[{tint.Offset / 4}]";
        var game = Assert.NotNull(Content.Templates.Get(GameBeam), "the game's follow beam");
        Assert.Equal(BeamVfx, game.Get("VfxComponentResource.vfx").Guid, "the game's follow beam carries the beam VFX");
        Assert.Equal(3, CoreSpells.TintBeams(), "all three beams take their tint again (as at each world load)");
        var plain = Assert.NotNull(Content.ItemData.Get("Ammo_T5_Spell_Fog_Beam_Channel_lvl30"), "Shroud Beam");
        var eternal = Assert.NotNull(Content.ItemData.Get("Ammo_T7_Spell_Fog_Beam_Channel_lvl45_Eternal"), "Eternal Shroud Beam");
        Assert.Equal(plain.Get("sequences[0].sequence").Guid, eternal.Get("sequences[0].sequence").Guid, "the game's two Shroud Beams share one cast");
        foreach (var (spell, cast, beam, word) in Beams)
        {
            var sequence = Assert.NotNull(Content.Sequences.Get(G(spell) + ".cast"), $"{spell}: its cast");
            Assert.Equal(cast, sequence.Guid, $"{spell}: the cast's GUID");
            Assert.Equal(beam, sequence.Get("events[SpawnEntityEvent#0].templateReference").Guid, $"{spell}: the cast places its own beam");
            var template = Assert.NotNull(Content.Templates.Get(G(spell) + ".beam"), $"{spell}: its beam");
            Assert.Equal(beam, template.Guid, $"{spell}: the beam's GUID");
            Assert.Equal(BeamVfx, template.Get("VfxComponentResource.vfx").Guid, $"{spell}: the beam carries the beam VFX");
            Assert.Equal((double)word, template.GetNumber(colourWord), $"{spell}: the beam's colour");
            Assert.True(CoreSpells.BeamTints.Any(t => t.Template == G(spell) + ".beam" && t.Rgba == word), $"{spell}: the code tints it so");
            foreach (var item in new[] { G(spell), G(spell + "-eternal") })
                Assert.Equal(cast, Assert.NotNull(Content.ItemData.Get(item), item).Get("sequences[0].sequence").Guid, $"{item}: casts {spell}'s own beam");
        }
    }

    /// <summary>A direct hit of Fire Breath or Meteor burns, of Ice Beam slows, of Drain Life (or anything else) neither; each copy's two
    /// items are their spell; one foe gets one buff once a second at most, so a beam refreshes it.</summary>
    [KilnTest]
    public void Fire_Breath_and_Meteor_hits_burn_and_Ice_Beam_hits_slow()
    {
        foreach (var copy in Copies)
        {
            var item = new ItemId(Assert.NotNull(Content.Items.Get(G(copy.Name)), copy.Name).Id);
            var want = copy.Name.Split('-')[0] switch
            {
                "fire" => CoreSpells.Spell.FireBreath,
                "ice" => CoreSpells.Spell.IceBeam,
                "meteor" => CoreSpells.Spell.Meteor,
                _ => CoreSpells.Spell.DrainLife,
            };
            Assert.Equal(want, CoreSpells.SpellOf(item), $"{copy.Name}: its spell");
        }
        Assert.Equal(CoreSpells.Spell.None, CoreSpells.SpellOf(ItemId.None), "no item is no core spell");
        Assert.Equal(CoreSpells.Burning, CoreSpells.StatusOf(CoreSpells.Spell.FireBreath)?.Buff, "Fire Breath burns");
        Assert.Equal(CoreSpells.Burning, CoreSpells.StatusOf(CoreSpells.Spell.Meteor)?.Buff, "Meteor burns");
        Assert.Equal(CoreSpells.FrostSlow, CoreSpells.StatusOf(CoreSpells.Spell.IceBeam)?.Buff, "Ice Beam slows");
        Assert.Null(CoreSpells.StatusOf(CoreSpells.Spell.DrainLife), "Drain Life puts nothing on");
        Assert.Null(CoreSpells.StatusOf(CoreSpells.Spell.None), "nothing else either");
        var foe = new EntityId(0x7fff_ff10u);
        try
        {
            Assert.True(CoreSpells.TakeApply(foe, CoreSpells.Burning, 50_000), "the first hit burns");
            Assert.True(!CoreSpells.TakeApply(foe, CoreSpells.Burning, 50_250), "the next beam hit a quarter second later does not apply it again");
            Assert.True(CoreSpells.TakeApply(foe, CoreSpells.FrostSlow, 50_250), "another buff is its own count");
            Assert.True(CoreSpells.TakeApply(foe, CoreSpells.Burning, 51_000), "a second on, it is refreshed");
        }
        finally { CoreSpells.Forget(foe); }
    }

    /// <summary>Ice Beam freezes a foe after about 3 s of hits without a break; a break starts the count again; after a freeze the next
    /// needs 3 s more once it has ended; each caster counts on their own.</summary>
    [KilnTest]
    public void Ice_Beam_freezes_a_foe_after_three_seconds_of_hits()
    {
        var caster = new EntityId(0x7fff_ffe3u);
        var other = new EntityId(0x7fff_ffe4u);
        var foe = new EntityId(0x7fff_ff11u);
        CoreSpells.Forget(caster);
        CoreSpells.Forget(other);
        long t = 100_000;
        bool Run(EntityId who, long from, long to)
        {
            var froze = false;
            for (t = from; t <= to; t += 250) froze |= CoreSpells.FreezeHit(who, foe, t);
            return froze;
        }
        Assert.True(!Run(caster, 100_000, 102_750), "under 3 s of hits: no freeze");
        Assert.True(CoreSpells.FreezeHit(caster, foe, 103_000), "3 s of hits freeze it");
        Assert.True(!Run(caster, 103_250, 107_250), "no second freeze until 3 s after the first has ended");
        Assert.True(CoreSpells.FreezeHit(caster, foe, 107_500), "then the next");
        Assert.True(!Run(caster, 110_000, 111_000) && !Run(caster, 112_000, 114_750), "a break of a second starts the count again");
        Assert.True(!Run(other, 100_000, 102_750), "another caster's beam counts on its own");
        CoreSpells.Forget(caster);
        CoreSpells.Forget(other);
    }

    /// <summary>The live check, with a player in the game (skipped with nobody): the frost slow goes on as a game buff through the path
    /// the hits use, and the freeze status is a stun (Kiln keeps a hold record only for a shield or a stun, and it has no shield; a player
    /// is rooted, a creature held).</summary>
    [KilnTest(TimeoutSeconds = 30)]
    public async Task The_frost_slow_goes_on_and_the_freeze_is_a_stun(TestContext t)
    {
        var player = Players.All.FirstOrDefault();
        if (player == null) { Assert.Skip("no player in the game"); return; }
        var freeze = Assert.NotNull(Blocks.Find(CoreSpells.FreezeStatus, Mod), "the freeze's block");
        try
        {
            await CoreSpells.ApplyAsync(player.Entity, CoreSpells.FrostSlow, TimeSpan.FromSeconds(3), EntityId.None);
            await Abilities.ApplyBuff(player.Entity, freeze.Guid, CoreSpells.Freeze, EntityId.None);
            await t.Until(() => Abilities.BuffsOf(player.Entity).Any(b => b.Id == CoreSpells.FrostSlow), TimeSpan.FromSeconds(5), "the frost slow is on the player");
            await t.Until(() => Blocks.StatusOn(player.Entity, freeze) != null, TimeSpan.FromSeconds(5), "the freeze holds the player as a stun");
        }
        finally
        {
            _ = await Abilities.RemoveBuff(player.Entity, CoreSpells.FrostSlow);
            _ = await Abilities.RemoveBuff(player.Entity, freeze.Guid);
        }
    }

    /// <summary>Drain Life's heal shows as the game's green glow on its caster, at most once every 0.6 s however often the beam hits.</summary>
    [KilnTest]
    public void Drain_Lifes_heal_glows_at_most_once_every_six_tenths_of_a_second()
    {
        var caster = new EntityId(0x7fff_ffd7u);
        CoreSpells.Forget(caster);
        Assert.True(CoreSpells.DrainGlowDue(caster, 10_000), "the first heal glows");
        Assert.True(!CoreSpells.DrainGlowDue(caster, 10_300), "not again 0.3 s later");
        Assert.True(CoreSpells.DrainGlowDue(caster, 10_000 + CoreSpells.DrainGlowMs), "again 0.6 s later");
        CoreSpells.Forget(caster);
    }
}
