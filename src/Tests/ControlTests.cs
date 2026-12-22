// SPDX-License-Identifier: MIT
// In-server tests for the conjuration and transmutation spells: `kiln test more-spells`. They read back what the blocks became in the
// running game's data (items, recipes, buffs, the restyled summon), and each Eternal twin's item, and they drive the rule that only an ammo
// cast of Word of Recall or Fly gives a charge back. What a spell does when cast needs a player; the live checks here use one if there is
// one, and skip if not. They cannot see a cast, a stun's effect on a creature, or a teleport.
using Kiln;
using Kiln.Testing;
using Assert = Kiln.Testing.Assert;

namespace MoreSpells;

public sealed class ControlTests
{
    [KilnTest]
    public void Fly_uses_Levitate_when_available_and_never_requests_swimming()
    {
        Assert.True(ControlSpells.FlightRules(false).FlightPose == FlightPose.Superman);
        var rule = ControlSpells.FlightRules(true);
        Assert.True(rule.CharacterFlight == CharacterFlightMode.Unlimited);
        Assert.True(rule.FlightPose == FlightPose.Levitate);
        // 0.3.0: a slow float, 3 m/s up and down (the game's 8 was far too fast), 7.5 while sprinting: the game's own x2.5 stays
        foreach (var levitate in new[] { true, false })
        {
            var r = ControlSpells.FlightRules(levitate);
            Assert.Equal<double?>(3.0, r.FlightVerticalSpeed, "Fly climbs and sinks at 3 m/s");
            Assert.True(r.FlightVerticalSprintFactor == null, "the game's sprint factor stays");
        }
        // an older Kiln on the player's game holds the slower climb back, and Fly still flies
        Assert.True(ControlSpells.SlowClimbDenied(["flightVerticalSpeedUnavailable"]));
        Assert.True(ControlSpells.SlowClimbDenied(["flightVerticalSprintFactorUnavailable"]));
        Assert.True(!ControlSpells.SlowClimbDenied(["characterFlight"]), "a host that forbids flight is a refusal, not a slow climb");
        Assert.True(!ControlSpells.SlowClimbDenied([]));
    }

    [KilnTest]
    public void Fly_defaults_on_for_fresh_hosts_and_preserves_existing_rules()
    {
        var folder = Directory.CreateTempSubdirectory("more-spells-flight-");
        try
        {
            var file = Path.Combine(folder.FullName, "rules.json");
            Assert.True(ControlSpells.SeedFlightPolicy(folder.FullName));
            using (var json = System.Text.Json.JsonDocument.Parse(File.ReadAllText(file)))
                Assert.True(json.RootElement.GetProperty("allowCharacterFlight").GetBoolean());
            Assert.True(!ControlSpells.SeedFlightPolicy(folder.FullName));
            foreach (var text in new[] { """{"allowCharacterFlight":false,"allowNoClip":true}""",
                         """{"allowCharacterFlight":true}""", """{"maxGlideSpeed":45}""", "{broken" })
            {
                File.WriteAllText(file, text);
                Assert.True(!ControlSpells.SeedFlightPolicy(folder.FullName));
                Assert.Equal(text, File.ReadAllText(file));
            }
            Assert.Equal(1, Directory.GetFiles(folder.FullName).Length);
        }
        finally { folder.Delete(true); }
    }

    private const string Mod = "more-spells";
    private const long Alchemist = 0xc86873f9;
    private static string G(string block) => $"{Mod}.{block}";

    /// <summary>One spell as designed: its level, mana, what the Alchemist asks for, and the game's damage field for the kind its first
    /// hit deals (null when it has none). The numbers are the first pass of the blocks; change them together.</summary>
    private sealed record Spell(string Name, int Level, int Mana, (string Item, int Count)[] Needs, string? Damage = null);

    private static readonly Spell[] Spells =
    [
        // conjuration
        new("web", 16, 32, [("Material_T1_SpiderGland", 6), ("Material_T3_Fossilized_Bone_Dust", 2), ("Material_T1_Resin", 5)]),
        new("spike-growth", 17, 65, [("Material_T3_Bronze_Bar", 1), ("Material_T3_Ammoniak_Gland", 2), ("Material_T1_Charcoal", 5)], "physicalPierceDamage"),
        new("stinking-cloud", 22, 82, [("Material_T4_Sulfur", 5), ("Material_T4_Nitrate", 3), ("Material_T4_FellMist", 1)], "poisonDamage"),
        new("spiritual-weapon", 24, 75, [("Material_T4_Lapislazuli", 5), ("Material_T4_Iron_Bar", 1), ("Material_T4_FellMist", 1)]),
        new("goodberry", 5, 20, [("Food_T1_raw_fruit_Red_Berries", 5), ("Material_T1_Bonemeal", 2), ("Material_T1_Resin", 2)]),
        new("word-of-recall", 26, 40, [("Material_T4_Lapislazuli", 8), ("Material_T4_Nitrate", 3), ("Material_T4_FellMist", 2)]),
        // transmutation
        new("thorn-lash", 8, 38, [("Material_T1_Resin", 5), ("Material_T1_Tar", 1), ("Material_T1_Bonemeal", 2)], "physicalPierceDamage"),
        new("gust-of-wind", 15, 16, [("Material_T3_Feather", 4), ("Material_T3_Fossilized_Bone_Dust", 2), ("Material_T1_Resin", 5)]),
        new("hold-person", 25, 38, [("Material_T4_Lapislazuli", 5), ("Material_T4_Nitrate", 3), ("Material_T4_FellMist", 2)]),
        new("slow", 21, 40, [("Material_T4_Lapislazuli", 6), ("Material_T4_Nitrate", 4)]),
        new("longstrider", 6, 12, [("Material_T1_Salt", 5), ("Material_T1_Resin", 3)]),
        new("feather-fall", 7, 12, [("Material_T1_Salt", 4), ("Material_T1_Bonemeal", 2), ("Material_T1_Resin", 2)]),
        new("haste", 23, 48, [("Material_T4_Lapislazuli", 5), ("Material_T4_Sulfur", 3), ("Material_T4_Nitrate", 2)]),
        new("fly", 37, 75, [("Material_T6_Gold_Bar", 1), ("Material_T6_Green_Vitriol_Dust", 5), ("Material_T6_Aquamarine_Dust", 3)]),
        new("light", 5, 3, [("Material_T1_Resin", 1)]),
    ];

    /// <summary>One Eternal twin as designed: its level, mana cost, the four game perks it takes (by name) then its signature perk (a perk block),
    /// and what its recipe takes besides 20 of its ammo spell.</summary>
    private sealed record Eternal(string Spell, int Level, int Mana, string[] GamePerks, string Signature, (string Item, int Count)[] Needs);

    private static readonly Eternal[] Eternals =
    [
        // conjuration
        new("web", 26, 38, ["Perk_Mana_Cost_Mod_5", "Perk_Recharge_Mana_T3", "Perk_Max_Adder_Health_T3", "Perk_Increase_Crit_Chance_Magic_3"], "web-sticky-hide",
            [("Material_T3_Bronze_Bar", 3), ("Material_T3_Fossilized_Bone_Dust", 8), ("Material_T3_Ammoniak_Gland", 6)]),
        new("spike-growth", 27, 76, ["Perk_Mana_Cost_Mod_5", "Perk_Max_Adder_Mana_T4", "Perk_Max_Adder_Health_T4", "Perk_Increase_Crit_Chance_Magic_4"], "spike-growth-thornmail",
            [("Material_T4_Iron_Bar", 3), ("Material_T4_Sulfur", 8), ("Material_T4_FellMist", 2)]),
        new("stinking-cloud", 32, 96, ["Perk_Mana_Cost_Mod_5", "Perk_Recharge_Mana_T4", "Perk_Max_Adder_Mana_T4", "Perk_Max_Adder_Health_T4"], "stinking-cloud-foul-breath",
            [("Material_T4_Sulfur", 10), ("Material_T4_Nitrate", 6), ("Material_T4_FellMist", 3)]),
        new("spiritual-weapon", 34, 90, ["Perk_Mana_Cost_Mod_5", "Perk_Recharge_Mana_T4", "Perk_Max_Adder_Health_T4", "Perk_Max_Adder_Mana_T4"], "spiritual-weapon-guardian-spirit",
            [("Material_T4_Lapislazuli", 12), ("Material_T4_Iron_Bar", 4), ("Material_T4_FellMist", 3)]),
        new("goodberry", 15, 22, ["Perk_Mana_Cost_Mod_5", "Perk_Recharge_Mana_T2", "Perk_Max_Adder_Health_T2", "Perk_Max_Adder_Stamina_T2"], "goodberry-wild-bounty",
            [("Material_T2_Amber", 8), ("Material_T2_Glow_Dust", 6)]),
        new("word-of-recall", 36, 45, ["Perk_Mana_Cost_Mod_5", "Perk_Recharge_Mana_T6", "Perk_Max_Adder_Stamina_T6", "Perk_Max_Adder_Health_T6"], "word-of-recall-travellers-stride",
            [("Material_T6_Gold_Bar", 2), ("Material_T6_Green_Vitriol_Dust", 8), ("Material_T6_Aquamarine_Dust", 4)]),
        // transmutation
        new("thorn-lash", 18, 44, ["Perk_Mana_Cost_Mod_5", "Perk_Recharge_Mana_T3", "Perk_Max_Adder_Health_T3", "Perk_Increase_Crit_Chance_Magic_3"], "thorn-lash-barbed-hide",
            [("Material_T3_Bronze_Bar", 2), ("Material_T3_Fossilized_Bone_Dust", 8), ("Material_T3_Ammoniak_Gland", 4)]),
        new("gust-of-wind", 25, 20, ["Perk_Mana_Cost_Mod_5", "Perk_Recharge_Stamina_T3", "Perk_Max_Adder_Stamina_T3", "Perk_Max_Adder_Health_T3"], "gust-of-wind-gale-ward",
            [("Material_T3_Bronze_Bar", 3), ("Material_T3_Fossilized_Bone_Dust", 8), ("Material_T3_Feather", 6)]),
        new("hold-person", 34, 46, ["Perk_Mana_Cost_Mod_5", "Perk_Recharge_Mana_T4", "Perk_Max_Adder_Mana_T4", "Perk_Increase_Crit_Chance_Magic_4"], "hold-person-numbing-touch",
            [("Material_T4_Lapislazuli", 12), ("Material_T4_Nitrate", 6), ("Material_T4_FellMist", 3)]),
        new("slow", 31, 48, ["Perk_Mana_Cost_Mod_5", "Perk_Recharge_Mana_T4", "Perk_Max_Adder_Health_T4", "Perk_Max_Adder_Mana_T4"], "slow-borrowed-time",
            [("Material_T4_Lapislazuli", 12), ("Material_T4_Nitrate", 6), ("Material_T4_FellMist", 2)]),
        new("longstrider", 16, 14, ["Perk_Mana_Cost_Mod_5", "Perk_Max_Adder_Stamina_T2", "Perk_Recharge_Stamina_T2", "Perk_Max_Adder_Health_T2"], "longstrider-easy-breath",
            [("Material_T2_Amber", 10), ("Material_T2_Glow_Dust", 8)]),
        new("feather-fall", 17, 15, ["Perk_Mana_Cost_Mod_5", "Perk_Max_Adder_Health_T2", "Perk_Max_Adder_Stamina_T2", "Perk_Recharge_Mana_T2"], "feather-fall-light-step",
            [("Material_T2_Amber", 8), ("Material_T2_CorruptedBoarTusk", 3)]),
        new("haste", 33, 56, ["Perk_Mana_Cost_Mod_5", "Perk_Recharge_Stamina_T4", "Perk_Max_Adder_Stamina_T4", "Perk_Skill_Level_Mage_QuickCharge_1"], "haste-quick-feet",
            [("Material_T4_Lapislazuli", 10), ("Material_T4_Sulfur", 6), ("Material_T4_Nitrate", 4)]),
        new("fly", 44, 88, ["Perk_Mana_Cost_Mod_5", "Perk_Recharge_Mana_T6", "Perk_Max_Adder_Stamina_T6", "Perk_Max_Adder_Health_T6"], "fly-wind-rider",
            [("Material_T6_Gold_Bar", 3), ("Material_T6_Aquamarine_Dust", 6), ("Material_T6_Pearl", 4)]),
        new("light", 15, 3, ["Perk_Mana_Cost_Mod_5", "Perk_Recharge_Mana_T2", "Perk_Max_Adder_Mana_T2", "Perk_Increase_Crit_Chance_Magic_2"], "light-radiance",
            [("Material_T2_Glow_Dust", 10), ("Material_T2_Amber", 6)]),
    ];

    /// <summary>The game's own eternal spell the twins start from (the builder's default): the item that does not deplete a charge.</summary>
    private const string GameEternal = "Ammo_T7_Spell_Fire_Ball_lvl45_Eternal";

    /// <summary>The statuses, VFX and the food the spells own, by block name.</summary>
    private static readonly string[] Parts =
    [
        // statuses
        "web-stuck", "spike-growth-snagged", "stinking-cloud-sickened", "goodberry-berry-fed", "word-of-recall-channel", "word-of-recall-jump",
        "thorn-lash-rooted", "hold-person-held",
        "slow-slowed", "longstrider-stride", "feather-fall-ward", "haste-quickened", "haste-lethargy", "fly-flight", "fly-landing", "light-orb",
        // VFX
        "light-orb-glow",
        // the berry
        "goodberry-berry",
    ];

    /// <summary>The statuses (each is a game buff).</summary>
    private static readonly string[] Statuses =
    [
        "web-stuck", "spike-growth-snagged", "stinking-cloud-sickened", "goodberry-berry-fed", "word-of-recall-channel", "word-of-recall-jump",
        "thorn-lash-rooted", "hold-person-held",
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
        foreach (var eternal in Eternals)
        {
            // the twin is no block of its own: the spell's handle names its item
            var spell = Assert.NotNull(Blocks.Find(eternal.Spell, Mod) as SpellHandle, $"{eternal.Spell}: a spell block");
            var twin = Assert.NotNull(spell.Eternal, $"{eternal.Spell}: its Eternal twin");
            Assert.Equal(G(eternal.Spell + "-eternal"), twin.GameName, $"{eternal.Spell}: the twin's item");
            Assert.NotNull(Blocks.Find(eternal.Signature, Mod), $"block {eternal.Signature}");
        }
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
            Assert.Equal((double)spell.Mana, data.Get("impactValues.ManaCost").Number, $"{spell.Name}: actual mana");
            Assert.Equal((double)spell.Mana, data.Get("uiValues[0].value").Number, $"{spell.Name}: mana");
            if (spell.Damage is { } field)
                Assert.InRange(data.Get("damageSetup.distribution." + field).Number, 0.999, 1.001, $"{spell.Name}: its first hit is all {field}");
        }
    }

    [KilnTest]
    public void Every_spell_is_made_at_the_Alchemist_in_its_stack_from_what_its_tier_asks()
    {
        foreach (var spell in Spells)
        {
            var recipe = Assert.NotNull(Content.Recipes.Get(G(spell.Name) + ".recipe"), $"{spell.Name}: the registered recipe");
            Assert.Equal(Alchemist, recipe.Get("workshopId").Integer, $"{spell.Name}: crafted at the Alchemist");
            Assert.Equal(spell.Needs.Length, recipe.Inputs.Count, $"{spell.Name}: number of ingredients");
            foreach (var (item, count) in spell.Needs)
                Assert.True(recipe.Inputs.Contains(RecipeStack.Of(item, count)), $"{spell.Name}: {count} x {item}");
            Assert.Equal(1, recipe.Outputs.Count, $"{spell.Name}: one product");
            var makes = spell.Name == "goodberry" ? 4 : 20;   // ten berries a cast: four charges a craft, not two hundred berries
            Assert.Equal(RecipeStack.Of(G(spell.Name), makes), recipe.Outputs[0], $"{spell.Name}: {makes} charges");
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
        // the programs of the blocks that act were lowered
        foreach (var name in new[] { "goodberry", "word-of-recall", "haste", "fly", "hold-person", "spiritual-weapon" })
            Assert.NotNull(Blocks.Lowered(name, Mod), $"{name}: what the block became");
        foreach (var name in new[] { "word-of-recall-channel", "word-of-recall-jump", "haste-quickened", "fly-flight", "hold-person-held", "thorn-lash-rooted" })
            Assert.NotNull(Blocks.Lowered(name, Mod), $"{name}: what the status became");
    }

    /// <summary>Haste's two natives, and since 0.2.3 the two that tell a player their Word of Recall jump was refused: the berries, the jump
    /// itself and Fly's flight are blocks and events.</summary>
    [KilnTest]
    public void The_natives_the_blocks_run_are_live()
    {
        foreach (var native in new[] { Natives.HasteOn, Natives.HasteOff, Natives.RecallBlocked, Natives.RecallBlockedAmmo })
            Assert.Equal(NativeState.Live, Abilities.Natives.StateOf(native.HashFor(Mod)), $"{native.Name}: in the server's native registry");
    }

    /// <summary>0.2.3: a refused Word of Recall or Fly says why in chat (before, a charge coming back was the only sign). Both jump statuses
    /// run the telling native when their teleport is refused, and the ammo jump still gives its charge back in the same effect.</summary>
    [KilnTest]
    public void A_refused_Word_of_Recall_or_Fly_tells_the_player_why()
    {
        Assert.Equal("Fly • This server doesn't allow flying, so you stay on the ground. Your charge came back. The host can allow it with"
            + " \"allowCharacterFlight\": true in Kiln's rules.json.",
            ControlSpells.RefusalText(Texts.En, ControlSpells.Flight, ControlSpells.FlyName, ControlSpells.FlightOffText, true, ControlSpells.FlightOffHint),
            "an ammo Fly refused: why, refund, how to allow it");
        Assert.Equal("Fly • " + Texts.Get(Texts.En, ControlSpells.FlightUnavailableText),
            ControlSpells.RefusalText(Texts.En, ControlSpells.Flight, ControlSpells.FlyName, ControlSpells.FlightUnavailableText, false),
            "an Eternal Fly held off by no build hook or another rule set: no rules.json hint");
        Assert.Equal("Word of Recall • You couldn't be carried home just now. Try again in a moment.",
            ControlSpells.RefusalText(Texts.En, ControlSpells.Recall, ControlSpells.RecallName, ControlSpells.RecallBlockedText, false),
            "an Eternal recall refused: no refund line");
        // 0.3.0: in the player's language, the spell's name too; the rules.json setting stays as the host writes it
        var french = ControlSpells.RefusalText(Texts.Fr, ControlSpells.Flight, ControlSpells.FlyName, ControlSpells.FlightOffText, true, ControlSpells.FlightOffHint);
        Assert.True(french.StartsWith("Vol • ", StringComparison.Ordinal) && french.Contains("\"allowCharacterFlight\": true", StringComparison.Ordinal),
            $"French: {french}");
        Assert.Equal("Wort der Rückkehr • " + Texts.Get(Texts.De, ControlSpells.RecallBlockedText),
            ControlSpells.RefusalText(Texts.De, ControlSpells.Recall, ControlSpells.RecallName, ControlSpells.RecallBlockedText, false), "German");
        foreach (var (status, native, refunds) in new[] { ("word-of-recall-jump", "RecallBlocked", false), ("word-of-recall-jump-ammo", "RecallBlockedAmmo", true) })
        {
            var block = Assert.NotNull(Blocks.Find(status, Mod) as BlockHandle<StatusBlock>, $"the status {status}").Block;
            var refused = block.OnApply?.SelectMany(r => r.Inline?.OnFail ?? []).Select(r => r.Inline).ToList() ?? [];
            Assert.True(refused.Any(e => e?.Run is { } run && (run.FullName ?? run.Name).EndsWith(native)), $"{status}: its refused teleport runs {native}");
            Assert.True(refused.Any(e => e?.Gives != null) == refunds, $"{status}: gives a charge back: {refunds}");
        }
    }

    /// <summary>The natives only post a ControlActionEvent: without MoreSpellsMod.OnLoad calling ControlSpells.Register nothing handles it, and
    /// Feather Fall, Word of Recall's countdown end and Fly's flight are off too. The cast handler tells an ammo cast from an Eternal's.</summary>
    [KilnTest]
    public void The_handlers_are_subscribed()
    {
        foreach (var type in new[] { typeof(ControlActionEvent), typeof(EntityFallEvent), typeof(BuffGainedEvent), typeof(BuffEndedEvent) })
            Assert.True(Events.Subscriptions.Any(s => s.Owner == Mod && s.Type == type && s.Active), $"a {type.Name} handler of {Mod}");
        Assert.True(ControlSpells.TracksCasts, "the SpellEvents.OnCast handler is on (without it no charge comes back)");
    }

    /// <summary>Word of Recall, Fly and Resurrection (0.3.0) share their statuses or effects with their Eternals, so the cast decides a refund: only the ammo version gives a
    /// charge back, once per cast, and the last cast wins. Each player's casts are their own. Drives the rule with the spells' real item ids.</summary>
    [KilnTest]
    public void Only_an_ammo_cast_of_Word_of_Recall_Fly_or_Resurrection_gives_a_charge_back_and_only_once()
    {
        EntityId a = new(0x7ff00001), b = new(0x7ff00002);
        foreach (var name in new[] { ControlSpells.Recall, ControlSpells.Flight, ControlSpells.Raise })
        {
            var spell = Assert.NotNull(Blocks.Find(name, Mod) as SpellHandle, $"{name}: a spell block");
            var eternal = Assert.NotNull(spell.Eternal, $"{name}: its Eternal").Id;
            Assert.False(ControlSpells.TakeAmmoCast(a, name), $"{name}: no cast seen, no charge back");

            ControlSpells.NoteCast(a, spell.Id);
            Assert.True(ControlSpells.TakeAmmoCast(a, name), $"{name}: the ammo version gives its charge back");
            Assert.False(ControlSpells.TakeAmmoCast(a, name), $"{name}: and only once");

            ControlSpells.NoteCast(a, eternal);
            Assert.False(ControlSpells.TakeAmmoCast(a, name), $"{name}: the Eternal gives nothing back");

            ControlSpells.NoteCast(a, spell.Id);
            ControlSpells.NoteCast(a, eternal);
            Assert.False(ControlSpells.TakeAmmoCast(a, name), $"{name}: an Eternal cast after the ammo one gives nothing back");

            ControlSpells.NoteCast(a, eternal);
            ControlSpells.NoteCast(b, spell.Id);
            Assert.False(ControlSpells.TakeAmmoCast(a, name), $"{name}: another player's ammo cast is not this player's");
            Assert.True(ControlSpells.TakeAmmoCast(b, name), $"{name}: it is the other player's");

            ControlSpells.NoteCast(a, Assert.NotNull(Blocks.Find("light", Mod), "light").Id);
            Assert.False(ControlSpells.TakeAmmoCast(a, name), $"{name}: another spell's cast is no cast of it");
        }
    }

    /// <summary>Word of Recall jumps only when a countdown seen to start runs out: a death, a cure or a leave ends it with nothing, a countdown
    /// never seen to start (brought back from a save) does nothing, and one countdown jumps at most once.</summary>
    [KilnTest]
    public void Word_of_Recall_jumps_only_when_a_countdown_it_saw_start_runs_out_and_only_once()
    {
        EntityId who = new(0x7ff00003);
        const int full = ControlSpells.CountdownMs;
        bool RanOut(BuffEndReason reason, long now, string? mod = null) => ControlSpells.CountdownRanOut(who, reason, mod, now);
        Assert.False(RanOut(BuffEndReason.Expired, 9000), "a countdown not seen to start: no jump");
        foreach (var early in new[] { BuffEndReason.Removed, BuffEndReason.TargetGone })
        {
            ControlSpells.CountdownStarted(who, 1000);
            Assert.False(RanOut(early, 1000 + full - 1), $"ended early ({early}): no jump");
            Assert.False(RanOut(BuffEndReason.Expired, 9000), $"and nothing is left of it after {early}");
        }
        ControlSpells.CountdownStarted(who, 1000);
        ControlSpells.CountdownStarted(who, 1000);   // a recast refreshes the one countdown
        Assert.True(RanOut(BuffEndReason.Expired, 1000 + full), "ran out: the jump");
        Assert.False(RanOut(BuffEndReason.Expired, 1000 + full), "one countdown, one jump");
        // Kiln up to 0.2.0-dev.33.26 calls a status that runs out "Removed": its time says that it did
        ControlSpells.CountdownStarted(who, 1000);
        Assert.True(RanOut(BuffEndReason.Removed, 1000 + full), "it lasted its time: the jump, whatever the end is called");
        ControlSpells.CountdownStarted(who, 1000);
        Assert.False(RanOut(BuffEndReason.Removed, 1000 + full, "another-mod"), "a mod took it off in its last moment: no jump");
        ControlSpells.CountdownStarted(who, 1000);
        Assert.False(RanOut(BuffEndReason.TargetGone, 1000 + full), "whoever left or died in its last moment: no jump");
        // cast again, the countdown starts again, and only the cast says so
        ControlSpells.CountdownStarted(who, 1000);
        ControlSpells.RecallReleased(who, 4000);
        Assert.False(RanOut(BuffEndReason.Removed, 1000 + full), "taken off two seconds after a recast: no jump");
        ControlSpells.RecallReleased(who, 900);
        ControlSpells.CountdownStarted(who, 1000);
        Assert.True(RanOut(BuffEndReason.Removed, 1000 + full), "the cast it began with takes nothing from it");
    }

    /// <summary>A host who goes back to the menu and loads a world again is the same player to the mod: a countdown from before is not one it
    /// saw start in this world.</summary>
    [KilnTest]
    public void Word_of_Recall_forgets_its_countdowns_and_casts_with_the_world()
    {
        EntityId who = new(0x7ff00004);
        ControlSpells.CountdownStarted(who, 1000);
        ControlSpells.RecallReleased(who, 1000);
        ControlSpells.ForgetCasts();
        Assert.False(ControlSpells.CountdownRanOut(who, BuffEndReason.Expired, null, 60_000), "the last world's countdown: no jump");
    }

    /// <summary>Each Eternal is one Legendary item of the level and mana cost designed, with the item flags and stack of the game's own
    /// eternal (the item that does not deplete a charge: the twin starts from it), four of the game's stat perks and its signature perk
    /// last. The ammo spell is the opposite: it stacks.</summary>
    [KilnTest]
    public void Every_Eternal_is_one_Legendary_item_that_is_not_used_up_with_four_stat_perks_and_its_signature_perk_last()
    {
        var game = Assert.NotNull(Content.ItemData.Get(GameEternal), "the game's eternal the twins start from");
        foreach (var e in Eternals)
        {
            var name = e.Spell + "-eternal";
            Assert.NotNull(Content.Items.Get(G(name)), $"{name}: the item");
            var data = Assert.NotNull(Content.ItemData.Get(G(name)), $"{name}: the item's data");
            var ammo = Assert.NotNull(Content.ItemData.Get(G(e.Spell)), $"{e.Spell}: the ammo spell's data");
            Assert.True(ammo.Get("maxStackSize").Number > 1, $"{e.Spell}: the ammo spell stacks");
            Assert.Equal(1.0, data.Get("maxStackSize").Number, $"{name}: one per stack");
            Assert.Equal(game.Get("maxStackSize").Number, data.Get("maxStackSize").Number, $"{name}: the game's eternal's stack");
            Assert.Equal("Legendary", data.Get("rarity").Name, $"{name}: rarity");
            Assert.Equal(game.Get("flags").Name, data.Get("flags").Name, $"{name}: the game's eternal's item flags (an item entity of its own: {data.Get("flags").Name})");
            Assert.Equal((double)e.Level, data.Get("itemLevelRange.minLevel").Number, $"{name}: level");
            Assert.Equal((double)e.Level, data.Get("itemLevelRange.maxLevel").Number, $"{name}: one level");
            Assert.Equal((double)e.Mana, data.Get("impactValues.ManaCost").Number, $"{name}: actual mana");
            Assert.Equal((double)e.Mana, data.Get("uiValues[0].value").Number, $"{name}: mana");
            Assert.True(e.Mana >= Spells.First(x => x.Name == e.Spell).Mana, $"{name}: Eternal price before perks");
            Assert.True(e.Level > Spells.First(x => x.Name == e.Spell).Level, $"{name}: a higher level than its ammo spell");
            Assert.Equal(4, e.GamePerks.Length, $"{name}: four stat perks designed");
            for (var i = 0; i < 4; i++)
            {
                var perk = Assert.NotNull(Content.Perks.Get(e.GamePerks[i]), $"{name}: the game's perk {e.GamePerks[i]}");
                Assert.Equal(perk.Guid, data.Get($"perkReferences[{i}]").Guid, $"{name}: perk {i}");
            }
            var signature = Assert.NotNull(Blocks.Find(e.Signature, Mod), $"{name}: signature perk block {e.Signature}");
            Assert.Equal(signature.Guid, data.Get("perkReferences[4]").Guid, $"{name}: the signature perk is the fifth");
        }
    }

    /// <summary>An Eternal is made from twenty of its ammo spell and rare materials of its tier, at the Alchemist, one at a time.</summary>
    [KilnTest]
    public void Every_Eternal_is_made_at_the_Alchemist_from_twenty_of_its_spell_and_rare_materials()
    {
        foreach (var e in Eternals)
        {
            var name = e.Spell + "-eternal";
            var recipe = Assert.NotNull(Content.Recipes.Get(G(name) + ".recipe"), $"{name}: the recipe");
            Assert.Equal(Alchemist, recipe.Get("workshopId").Integer, $"{name}: the Alchemist");
            Assert.Equal(e.Needs.Length + 1, recipe.Inputs.Count, $"{name}: how many ingredients");
            Assert.True(recipe.Inputs.Contains(RecipeStack.Of(G(e.Spell), 20)), $"{name}: 20 of {e.Spell}");
            foreach (var (item, count) in e.Needs)
                Assert.True(recipe.Inputs.Contains(RecipeStack.Of(item, count)), $"{name}: {count} x {item}");
            Assert.Equal(1, recipe.Outputs.Count, $"{name}: one product");
            Assert.Equal(RecipeStack.Of(G(name), 1), recipe.Outputs[0], $"{name}: makes one");
        }
    }

    /// <summary>The new parts the 32.37 fixes use are in the game's data: Goodberry's berries are an item the game can give; Spiritual Weapon's
    /// totem is a copy of the game's own that lives as long as the spell says (the game's ends itself after 9 s); Hold Person and Thorn Lash's statuses are buffs of the game that were lowered with their controls.</summary>
    [KilnTest]
    public void Goodberry_gives_a_berry_the_game_can_give_and_Spiritual_Weapon_summons_a_copy_of_the_games_totem()
    {
        var berry = Assert.NotNull(Blocks.Find("goodberry-berry", Mod), "the berry block");
        Assert.NotNull(Items.Lookup(berry.GameName), $"the game finds the berry {berry.GameName}, the item Goodberry gives");
        var goodberry = Assert.NotNull(Blocks.Lowered("goodberry", Mod), "what Goodberry became");
        Assert.True(goodberry.Contains("\"programs\"", StringComparison.Ordinal), "Goodberry has a program: the gives effect");
        Assert.NotNull(Content.Templates.Get(G("spiritual-weapon.summon")), "Spiritual Weapon's copy of the totem");
        var weapon = Assert.NotNull(Blocks.Lowered("spiritual-weapon", Mod), "what Spiritual Weapon became");
        Assert.True(weapon.Contains("spiritual-weapon.summon", StringComparison.Ordinal), "it summons its copy of the game's totem");
    }

    /// <summary>Hold Person's and Thorn Lash's statuses carry a control (stun, root), so Kiln made them a program and a hold; the stun takes the
    /// game's stunned icon. Word of Recall's jump is a status that teleports on being applied.</summary>
    [KilnTest]
    public void Hold_Persons_stun_Thorn_Lashs_root_and_Word_of_Recalls_jump_are_statuses_with_programs()
    {
        foreach (var name in new[] { "hold-person-held", "thorn-lash-rooted", "word-of-recall-jump", "word-of-recall-jump-ammo" })
        {
            var lowered = Assert.NotNull(Blocks.Lowered(name, Mod), $"{name}: what the status became");
            Assert.True(lowered.Contains("\"programs\"", StringComparison.Ordinal), $"{name}: a program of its own");
        }
        Assert.Equal(4.0, Assert.NotNull(Content.Buffs.Get(Assert.NotNull(Blocks.Find("hold-person-held", Mod), "block").GameName), "Held, the game's buff").Get("defaultLifeTime").Number, "Held lasts 4 s");
        Assert.Equal(1.0, Assert.NotNull(Content.Buffs.Get(Assert.NotNull(Blocks.Find("thorn-lash-rooted", Mod), "block").GameName), "Rooted by Thorns, the game's buff").Get("defaultLifeTime").Number, "the root lasts 1 s");
    }

    /// <summary>A signature perk is a perk of the game with its text and, for a stat, its number: a perk block in the game's perk data.</summary>
    [KilnTest]
    public void Every_signature_perk_is_a_perk_of_the_game()
    {
        foreach (var e in Eternals)
        {
            var perk = Assert.NotNull(Blocks.Find(e.Signature, Mod), $"{e.Signature}: the block");
            Assert.NotNull(Content.Perks.Get(perk.GameName), $"{e.Signature}: the game's perk ({perk.GameName})");
        }
    }

    /// <summary>With a player in the game: Feather Fall's ward goes on as a buff and is listed on them (what the fall handler reads); Kiln
    /// finds the player's respawn point (what Word of Recall's teleport and its refund check read); and Hold Person's stun on a player is
    /// a status Kiln tracks with no creature hold (a player is only rooted, as its text says). Skipped with nobody in the game.</summary>
    [KilnTest(TimeoutSeconds = 20)]
    public async Task Feather_fall_ward_goes_on_a_player_as_a_buff(TestContext t)
    {
        var player = Players.All.FirstOrDefault(p => p.InGame && !p.Entity.IsNone);
        if (player == null) { Assert.Skip("no player in the game"); return; }
        var ward = Assert.NotNull(Blocks.Find("feather-fall-ward", Mod), "the ward's block");
        var home = Players.RespawnPointOf(player.Entity);
        Assert.NotNull(home, "Word of Recall's teleport to respawn resolves: the player's respawn point is known");
        Assert.True(!home!.SpawnPoint.IsNone, "it names a spawn point entity to land on");

        var held = Assert.NotNull(Blocks.Find("hold-person-held", Mod), "Held's block");
        try
        {
            await Abilities.ApplyBuff(player.Entity, ward.Guid, TimeSpan.FromSeconds(5), player.Entity);
            await t.Until(() => Abilities.BuffsOf(player.Entity).Any(b => b.Id == ward.Id),
                TimeSpan.FromSeconds(2), "the ward is among the player's buffs");
            await Abilities.ApplyBuff(player.Entity, held.Guid, TimeSpan.FromSeconds(2), player.Entity);
            await t.Until(() => Blocks.StatusOn(player.Entity, held) != null,
                TimeSpan.FromSeconds(2), "Kiln tracks the stun while it runs");
            var hold = Assert.NotNull(Blocks.StatusOn(player.Entity, held), "the stun is active");
            Assert.False(hold.Held, "a player is rooted, not held as a creature is");
        }
        finally
        {
            _ = await Abilities.RemoveBuff(player.Entity, held.Guid);
            _ = await Abilities.RemoveBuff(player.Entity, ward.Guid);
        }
    }
}
