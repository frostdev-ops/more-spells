using System.Text.Json;
using Kiln;

internal static class SpellCatalog
{
    private static JsonElement Read(string path) => JsonSerializer.Deserialize<JsonElement>(
        File.ReadAllText(path), new JsonSerializerOptions { ReadCommentHandling = JsonCommentHandling.Skip });

    private static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidDataException(message);
    }

    // Every spell that makes a zone is held in place on a Kiln that lets zones fly off (CoreSpells.HoldZones), and Cloudkill rolls level.
    public static void ZonesStayWhereTheyAreCast()
    {
        var zones = Directory.EnumerateFiles("blocks", "*.json").Select(Read)
            .SelectMany(b => b.TryGetProperty("spells", out var spells) ? spells.EnumerateObject().ToArray() : [])
            .Where(s => s.Value.TryGetProperty("delivery", out var d) && d.GetProperty("type").GetString() == "zone").ToList();
        Check(zones.Select(z => z.Name).Order().SequenceEqual(MoreSpells.CoreSpells.Zones.Order()), "CoreSpells.Zones and the blocks' zone spells differ");
        foreach (var zone in zones)
            if (zone.Value.GetProperty("delivery").TryGetProperty("moves", out var moves) && moves.GetProperty("toward").GetString() == "forward")
                Check(zone.Value.GetProperty("delivery").TryGetProperty("facing", out var facing) && facing.GetString() == "level",
                    $"{zone.Name}: a zone that goes forward must face level, or it goes into the ground when its caster looks down");
    }

    // Use the host's actual GUID algorithm, independently of the Python manifest generator.
    public static void IconsAndRecipes()
    {
        var icons = Read("assets/assets.json").GetProperty("entries").EnumerateArray()
            .Where(e => e.GetProperty("kind").GetString() == "icon")
            .ToDictionary(e => e.GetProperty("guid").GetGuid(), e => e.GetProperty("file").GetString());
        var seen = new HashSet<string>();
        void Item(string name, Guid id, JsonElement recipe, int count, int spent)
        {
            var file = $"icons/{name}.png";
            Check(seen.Add(name) && icons.Remove(id, out var icon) && icon == file &&
                File.Exists(Path.Combine("assets", file)), $"{name}: missing, duplicate or incorrect icon for {id}");
            Check(recipe.GetProperty("station").GetString() == "0xc86873f9", $"{name}: expected Alchemist");
            var eternal = name.EndsWith("-eternal");
            Check(count == (eternal ? 1 : name == "goodberry" ? 4 : 20), $"{name}: unexpected craft count {count}");
            if (eternal) Check(spent == 20, $"{name}: expected 20 charges of its base spell");
        }

        foreach (var path in Directory.EnumerateFiles("blocks", "*.json"))
        {
            if (!Read(path).TryGetProperty("spells", out var spells)) continue;
            foreach (var spell in spells.EnumerateObject())
            {
                var key = spell.Value.TryGetProperty("was", out var was) ? was.GetString() : spell.Name;
                if (spell.Name == "orbital-strike")
                {
                    var id = BlockIds.Derive("more-spells", "item", key);
                    Check(!spell.Value.TryGetProperty("recipe", out _) && !spell.Value.TryGetProperty("eternal", out _)
                        && spell.Value.GetProperty("like").GetString() == EternalSpell.DefaultStarter
                        && spell.Value.GetProperty("maxCharges").GetInt32() == 1,
                        "Orbital Strike must be a single reusable creative-only item");
                    Check(icons.Remove(id, out var icon) && icon == "icons/orbital-strike.png" &&
                        File.Exists(Path.Combine("assets", icon)), "Missing Orbital Strike icon");
                    continue;
                }
                var twin = spell.Value.GetProperty("eternal");
                Check(twin.GetProperty("perks").GetArrayLength() == 5, $"{spell.Name}: expected five perks");
                if (twin.TryGetProperty("level", out var level))
                    Check(level.GetInt32() >= spell.Value.GetProperty("level").GetInt32(),
                        $"{spell.Name}: Eternal level below its base spell");
                var recipe = spell.Value.GetProperty("recipe");
                Item(spell.Name, BlockIds.Derive("more-spells", "item", key), recipe, recipe.GetProperty("makes").GetInt32(), 0);
                recipe = twin.GetProperty("recipe");
                Item(spell.Name + "-eternal", BlockIds.Derive("more-spells", "item", key + "-eternal"), recipe,
                    recipe.GetProperty("makes").GetInt32(), recipe.GetProperty("needs").GetProperty("more-spells." + spell.Name).GetInt32());
            }
        }
        var core = Read("content/core.json");
        var recipes = core.GetProperty("recipes").GetProperty("add").EnumerateArray()
            .ToDictionary(r => r.GetProperty("outputs")[0].GetProperty("item").GetString());
        foreach (var item in core.GetProperty("items").GetProperty("add").EnumerateArray())
        {
            var name = item.GetProperty("name").GetString();
            var recipe = recipes[name];
            var spent = 0;
            if (name.EndsWith("-eternal"))
            {
                Check(item.GetProperty("perks").GetArrayLength() == 5, $"{name}: expected five perks");
                spent = recipe.GetProperty("inputs").EnumerateArray().Single(i =>
                    i.GetProperty("item").GetString() + "-eternal" == name).GetProperty("count").GetInt32();
            }
            Item(name["more-spells.".Length..], item.GetProperty("guid").GetGuid(), recipe,
                recipe.GetProperty("outputs")[0].GetProperty("count").GetInt32(), spent);
        }
        Check(seen.Count == 146 && icons.Count == 0, $"Expected 73 pairs, found {seen.Count} items and {icons.Count} unused icons");
    }

    // Pre-perk prices. The four native copies take their price from impactValues instead of a spell block.
    public static void ManaBudgets()
    {
        var prices = new Dictionary<string, (int Charge, int Eternal)>();
        foreach (var path in Directory.EnumerateFiles("blocks", "*.json"))
        {
            if (!Read(path).TryGetProperty("spells", out var spells)) continue;
            foreach (var s in spells.EnumerateObject())
            {
                int mana = s.Value.GetProperty("cast").GetProperty("manaCost").GetInt32();
                if (s.Name == "orbital-strike")
                {
                    Check(mana == 0, "Creative Orbital Strike stays free");
                    continue;
                }
                var twin = s.Value.GetProperty("eternal");
                prices.Add(s.Name, (mana, twin.TryGetProperty("manaCost", out var cost) ? cost.GetInt32() : mana));
            }
        }
        var items = Read("content/core.json").GetProperty("items");
        int Price(string id) => items.GetProperty(id).GetProperty("impactValues.ManaCost").GetInt32();
        foreach (var item in items.GetProperty("add").EnumerateArray())
        {
            var name = item.GetProperty("name").GetString();
            if (!name.EndsWith("-eternal"))
                prices.Add(name["more-spells.".Length..], (Price(name), Price(name + "-eternal")));
        }
        Check(prices.Count == 73, "Expected 73 priced pairs");
        foreach (var (name, (charge, eternal)) in prices)
            Check(charge > 0 && eternal >= charge && eternal <= 400, $"{name} mana {charge}/{eternal} outside the pre-perk budget");
        Check(prices["thorn-lash"].Charge is >= 34 and <= 50, "A pull with a bolt must be priced like a bolt");
        Check(prices["false-life"].Charge < prices["armor-of-agathys"].Charge, "A plain shield should be cheaper than retaliation");
        Check(prices["blink"].Eternal < prices["dimension-door"].Charge, "A short jump should be cheaper than a party portal");
    }

    public static void SustainedDamage()
    {
        var spells = Read("blocks/greater-evocation.json").GetProperty("spells");
        // Every primary pulse must opt out of repeated staff power. Kiln scales flat hits with mul.
        foreach (var (name, kind, pulses, power, eternal) in new[] {
            ("moonbeam", "fire", 10, 20, 30), ("flaming-sphere", "fire", 60, 4, 6),
            ("call-lightning", "lightning", 8, 52, 78), ("wall-of-fire", "fire", 15, 18, 27) })
        {
            var spell = spells.GetProperty(name);
            var zone = spell.GetProperty("delivery");
            var hit = zone.GetProperty("effects")[0].GetProperty("damage");
            Check(zone.GetProperty("seconds").GetDouble() / zone.GetProperty("tickEvery").GetDouble() == pulses,
                $"{name} changed pulse budget");
            Check(hit.TryGetProperty("flat", out var flat) && flat.GetBoolean(), $"{name} repeats staff power");
            double unit = hit.GetProperty(kind).GetDouble();
            double multiplier = spell.GetProperty("eternal").GetProperty("damage").GetProperty("mul").GetDouble();
            Check(unit == power && unit * multiplier == eternal, $"{name} pulse power changed");
            if (name == "call-lightning")
                Check(spell.GetProperty("eternal").GetProperty("onHit")[0].GetProperty("damage")
                    .GetProperty("lightning").GetDouble() * multiplier == 39, "Lightning fork should hit for half");
        }
        var aura = Read("blocks/abjuration.json").GetProperty("statuses").GetProperty("spirit-guardians-aura");
        var pulse = aura.GetProperty("onTick")[0].GetProperty("area").GetProperty("effects")[0].GetProperty("damage");
        Check(pulse.GetProperty("flat").GetBoolean() &&
            pulse.GetProperty("shroud").GetDouble() * aura.GetProperty("seconds").GetDouble() / aura.GetProperty("tickEvery").GetDouble() == 300,
            "Guardians full contact budget changed");
    }

    // Each ammo spell's level by its item name (more-spells.<spell>): the spell blocks and the four copies in content/core.json.
    private static Dictionary<string, int> Levels()
    {
        var levels = new Dictionary<string, int>();
        foreach (var path in Directory.EnumerateFiles("blocks", "*.json"))
            if (Read(path).TryGetProperty("spells", out var spells))
                foreach (var s in spells.EnumerateObject())
                    if (s.Name != "orbital-strike")
                        levels.Add("more-spells." + s.Name, s.Value.GetProperty("level").GetInt32());
        foreach (var pair in Read("content/core.json").GetProperty("gear").EnumerateObject())
            if (!pair.Name.EndsWith("-eternal"))
                levels.Add(pair.Name, pair.Value.GetProperty("levels")[0].GetInt32());
        return levels;
    }

    /// <summary>The 73 ammo spells' keys ("fire-breath"), as the recipe names use them.</summary>
    public static IEnumerable<string> Spells() => Levels().Keys.Select(k => k["more-spells.".Length..]);

    public static void LootAndTiers()
    {
        var levels = Levels();
        var tables = Read("blocks/loot.json").GetProperty("lootTables");
        var found = new HashSet<string>();
        int[] minimum = [1, 12, 15, 21, 28, 37, 46, 56];
        for (var tier = 1; tier <= 7; tier++)
        foreach (var source in new[] { "treasure", "caster" })
        {
            var name = $"{source}-t{tier}";
            var table = tables.GetProperty(name);
            Check(table.GetProperty("pick").GetString() == "one" && !table.TryGetProperty("rolls", out _),
                $"{name} should pick just one stack");
            var choices = new HashSet<string>();
            foreach (var row in table.GetProperty("entries").EnumerateArray())
            {
                var item = row.GetProperty("item").GetString();
                Check(choices.Add(item) && levels.TryGetValue(item, out var level) &&
                    level >= minimum[tier - 1] && level < minimum[tier], $"{name}: invalid spell {item}");
                var min = row.GetProperty("countMin").GetInt32();
                var max = row.GetProperty("countMax").GetInt32();
                Check(min > 0 && min <= max && max <= (item == "more-spells.goodberry" ? 1 : 6),
                    $"{item} should drop a sample smaller than a craft");
                if (source == "treasure") Check(found.Add(item), $"{item} listed twice");
            }
            Check(choices.Count >= 2, $"{name}: expected a selection of spells");
        }
        Check(found.Count == 73 && found.SetEquals(levels.Keys), "Each ammo spell must be discoverable");
    }

    // 0.3.0's seven new spells: what their texts promise, read from the blocks the game gets.
    public static void NewSpellsOfThreeOh()
    {
        // Drenching Orb soaks the foes it splashes: 25% less lightning resistance for a while; the Eternal's Deep Soak adds to it.
        var evocation = Read("blocks/evocation.json");
        var statuses = evocation.GetProperty("statuses");
        var orb = evocation.GetProperty("spells").GetProperty("drenching-orb");
        var splash = orb.GetProperty("delivery").GetProperty("onImpact")[0].GetProperty("area");
        var soakedName = splash.GetProperty("effects")[0].GetProperty("applies").GetString()!;
        var soaked = statuses.GetProperty(soakedName);
        Check(splash.GetProperty("affects").GetString() == "enemies" && soaked.GetProperty("kind").GetString() == "debuff" &&
            soaked.GetProperty("modifies").GetProperty("resist-lightning").GetDouble() == -0.25 && soaked.GetProperty("seconds").GetDouble() >= 8,
            "Drenching Orb must soak the foes it splashes: 25% less lightning resistance for a while");
        var deep = evocation.GetProperty("perks").GetProperty("drenching-orb-deep-soak").GetProperty("onHit")[0]
            .GetProperty("applies").GetString()!;
        Check(deep != soakedName && statuses.GetProperty(deep).GetProperty("modifies")
            .GetProperty("resist-lightning").GetDouble() < 0, "Deep Soak must be a second status, so it adds to Soaked instead of replacing it");

        // The darts: Magic Missile's stream in four elements. Each Eternal hits about as much harder than its ammo spell as Magic Missile's.
        var greater = Read("blocks/greater-evocation.json").GetProperty("spells");
        double Hit(JsonElement spell, string kind) =>
            spell.GetProperty("delivery").GetProperty("onHit")[0].GetProperty("damage").GetProperty(kind).GetDouble();
        var missile = greater.GetProperty("magic-missile");
        var lift = missile.GetProperty("eternal").GetProperty("damage").GetProperty("shroud").GetDouble() / Hit(missile, "shroud");
        foreach (var (name, kind) in new[] { ("fire-darts", "fire"), ("frost-darts", "ice"), ("shocking-darts", "lightning"), ("venom-darts", "poison") })
        {
            var dart = greater.GetProperty(name);
            var eternal = dart.GetProperty("eternal").GetProperty("damage").GetProperty(kind).GetDouble() / Hit(dart, kind);
            Check(Math.Abs(eternal - lift) < 0.1, $"{name}: its Eternal should hit about {lift:0.00}x its ammo spell, as Magic Missile's ({eternal:0.00}x)");
            Check(dart.GetProperty("level").GetInt32() > missile.GetProperty("level").GetInt32() &&
                dart.GetProperty("cast").GetProperty("manaCost").GetInt32() > missile.GetProperty("cast").GetProperty("manaCost").GetInt32(),
                $"{name}: an element on top of Magic Missile comes later and costs more");
        }

        // Warding Circle's and Resurrection's texts say the numbers the blocks and the code use.
        var abjuration = Read("blocks/abjuration.json");
        var circle = abjuration.GetProperty("spells").GetProperty("warding-circle");
        var zone = circle.GetProperty("delivery");
        var ward = abjuration.GetProperty("statuses").GetProperty(zone.GetProperty("effects")[0].GetProperty("applies").GetString()!);
        var text = circle.GetProperty("description").GetString()!;
        Check(text.Contains($"{zone.GetProperty("seconds").GetInt32()} seconds") && text.Contains($"Every {zone.GetProperty("tickEvery").GetInt32()} seconds") &&
            text.Contains($"next {ward.GetProperty("absorbs").GetProperty("amount").GetInt32()} damage") && text.Contains("explosions"),
            "Warding Circle's text must say its time, its pulse, its shield and that explosions count");
        var raise = Read("blocks/healing.json").GetProperty("spells").GetProperty("resurrection");
        foreach (var said in new[] { raise.GetProperty("description").GetString()!, raise.GetProperty("eternal").GetProperty("description").GetString()! })
            Check(said.Contains($"within {MoreSpells.Resurrection.Reach:0} m") && said.Contains("half their health") &&
                MoreSpells.Resurrection.HealthShare == 0.5f, "Resurrection's texts must say the reach and the health the code gives");
    }

    public static void RecallRefund()
    {
        var statuses = Read("blocks/conjuration.json").GetProperty("statuses");
        var jump = statuses.GetProperty("word-of-recall-jump").GetProperty("onApply")[0];
        // 0.2.3: a refused jump tells the player why (the run natives); only the ammo jump gives a charge back
        var told = jump.GetProperty("onFail").EnumerateArray().Single();
        Check(!told.TryGetProperty("gives", out _), "Eternal or untracked recalls must never mint charges");
        Check(told.GetProperty("run").GetString() == "more-spells.RecallBlocked", "A refused Eternal recall must tell the player");
        var ammo = statuses.GetProperty("word-of-recall-jump-ammo").GetProperty("onApply")[0];
        Check(jump.GetProperty("teleport").GetProperty("to").GetString() == "respawn" &&
            ammo.GetProperty("teleport").GetProperty("to").GetString() == "respawn", "Recall must go home");
        var failed = ammo.GetProperty("onFail").EnumerateArray().Single();
        var refund = failed.GetProperty("gives");
        Check(refund.GetProperty("item").GetString() == "more-spells.word-of-recall" &&
            refund.GetProperty("count").GetInt32() == 1, "Failed ammo recall must refund exactly one charge");
        Check(failed.GetProperty("run").GetString() == "more-spells.RecallBlockedAmmo", "A refused ammo recall must tell the player");
    }
}
