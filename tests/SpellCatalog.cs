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
        Check(seen.Count == 132 && icons.Count == 0, $"Expected 66 pairs, found {seen.Count} items and {icons.Count} unused icons");
    }

    public static void LootAndTiers()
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
        Check(found.Count == 66 && found.SetEquals(levels.Keys), "Each ammo spell must be discoverable");
    }

    public static void RecallRefund()
    {
        var statuses = Read("blocks/conjuration.json").GetProperty("statuses");
        var jump = statuses.GetProperty("word-of-recall-jump").GetProperty("onApply")[0];
        Check(!jump.TryGetProperty("onFail", out _), "Eternal or untracked recalls must never mint charges");
        var ammo = statuses.GetProperty("word-of-recall-jump-ammo").GetProperty("onApply")[0];
        Check(jump.GetProperty("teleport").GetProperty("to").GetString() == "respawn" &&
            ammo.GetProperty("teleport").GetProperty("to").GetString() == "respawn", "Recall must go home");
        var refund = ammo.GetProperty("onFail").EnumerateArray().Single().GetProperty("gives");
        Check(refund.GetProperty("item").GetString() == "more-spells.word-of-recall" &&
            refund.GetProperty("count").GetInt32() == 1, "Failed ammo recall must refund exactly one charge");
    }
}
