// Offline: every text a player reads from More Spells has its French and German, in the form Kiln takes (0.3.0).
//   - Each block's English name and description (spells, their eternals, statuses, perks, abilities, items) and each copied spell's in
//     content/core.json has a "texts" entry for fr and de with the same field; an eternal needs its own name in each (Kiln names it
//     "Eternal ..." in English only).
//   - A language carries only "name" and "description", and a description only where the block has an English one (Kiln refuses the
//     block otherwise, lint KL109).
//   - The tables (i18n/fr.json, de.json) translate the current English: an English text that changed fails here until it is translated
//     again; the blocks carry exactly the tables' texts (tools/translations.py --write); the code's lines (i18n/en.json) all have theirs.
//   - Every translation has the English's numbers ("1.5" may be "1,5") and placeholders ({0}).
using System.Text.Json;
using System.Text.RegularExpressions;

namespace MoreSpells;

public static class Translations
{
    private static readonly string[] Languages = ["fr", "de"];
    private static readonly string[] Sections = ["spells", "statuses", "perks", "abilities", "items"];

    private static JsonElement Read(string path) => JsonSerializer.Deserialize<JsonElement>(File.ReadAllText(path),
        new JsonSerializerOptions { ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });

    /// <summary>Every block with English texts: its table key prefix, its English fields and its "texts" map.</summary>
    private static IEnumerable<(string Key, Dictionary<string, string> English, JsonElement? Texts)> Blocks()
    {
        foreach (var path in Directory.GetFiles("blocks", "*.json").Order(StringComparer.Ordinal))
        {
            var root = Read(path);
            foreach (var section in Sections)
            {
                if (!root.TryGetProperty(section, out var blocks)) continue;
                foreach (var block in blocks.EnumerateObject())
                {
                    var english = English(block.Value, "name");
                    if (english.Count > 0) yield return ($"{section}/{block.Name}", english, TextsOf(block.Value));
                    if (section == "spells" && block.Value.TryGetProperty("eternal", out var eternal))
                    {
                        var e = English(eternal, "name");
                        e.TryAdd("name", "Eternal " + english["name"]);
                        yield return ($"{section}/{block.Name}/eternal", e, TextsOf(eternal));
                    }
                }
            }
        }
        foreach (var item in Read("content/core.json").GetProperty("items").GetProperty("add").EnumerateArray())
            yield return ("content/" + item.GetProperty("name").GetString(), English(item, "displayName"), TextsOf(item));
    }

    private static Dictionary<string, string> English(JsonElement block, string nameField)
    {
        var fields = new Dictionary<string, string>();
        foreach (var (field, source) in new[] { ("name", nameField), ("description", "description") })
            if (block.TryGetProperty(source, out var v) && v.ValueKind == JsonValueKind.String && v.GetString() is { } s && s.Trim().Length > 0)
                fields[field] = s;
        return fields;
    }

    private static JsonElement? TextsOf(JsonElement block) => block.TryGetProperty("texts", out var t) ? t : null;

    /// <summary>The numbers of a text, sorted ("1,5" read as 1.5), without its placeholders.</summary>
    internal static string Numbers(string text) => string.Join(" ", Regex.Matches(Regex.Replace(text, @"\{\d+\}", ""), @"\d+(?:[.,]\d+)?")
        .Select(m => m.Value.Replace(',', '.')).Order(StringComparer.Ordinal));

    private static string Placeholders(string text) =>
        string.Join(" ", Regex.Matches(text, @"\{\d+\}").Select(m => m.Value).Order(StringComparer.Ordinal));

    private static void Same(string english, string translation, string what, List<string> problems)
    {
        if (Numbers(english) != Numbers(translation))
            problems.Add($"{what}: numbers [{Numbers(translation)}] where the English has [{Numbers(english)}]: {translation}");
        if (Placeholders(english) != Placeholders(translation))
            problems.Add($"{what}: placeholders [{Placeholders(translation)}] where the English has [{Placeholders(english)}]");
    }

    public static void Complete()
    {
        var problems = new List<string>();
        var tables = Languages.ToDictionary(l => l, l => Read($"i18n/{l}.json").EnumerateObject()
            .ToDictionary(p => p.Name, p => (En: p.Value.GetProperty("en").GetString()!, Text: p.Value.GetProperty("text").GetString()!)));
        var keys = new HashSet<string>();
        int blocks = 0, texts = 0;
        foreach (var (key, english, map) in Blocks())
        {
            blocks++;
            if (map is { } m)
            {
                foreach (var language in m.EnumerateObject())
                {
                    if (!Languages.Contains(language.Name)) problems.Add($"{key}: a language this mod doesn't translate: {language.Name}");
                    foreach (var field in language.Value.EnumerateObject())
                        if (field.Name is not ("name" or "description")) problems.Add($"{key}: {language.Name} has \"{field.Name}\": Kiln takes name and description only");
                    if (language.Value.TryGetProperty("description", out _) && !english.ContainsKey("description"))
                        problems.Add($"{key}: {language.Name} has a description but the block has no English one (Kiln refuses it, KL109)");
                }
            }
            foreach (var (field, en) in english)
            {
                var path = $"{key}/{field}";
                keys.Add(path);
                foreach (var language in Languages)
                {
                    var shown = map is { } t && t.TryGetProperty(language, out var lang) && lang.TryGetProperty(field, out var v) ? v.GetString() : null;
                    if (string.IsNullOrWhiteSpace(shown)) { problems.Add($"{path}: no {language} text in the blocks"); continue; }
                    texts++;
                    Same(en, shown, $"{path} ({language})", problems);
                    if (!tables[language].TryGetValue(path, out var entry)) problems.Add($"{path}: not in i18n/{language}.json");
                    else if (entry.En != en) problems.Add($"{path}: the English changed since its {language} translation; translate it again (i18n/{language}.json)");
                    else if (entry.Text != shown) problems.Add($"{path}: the blocks' {language} text differs from i18n/{language}.json (tools/translations.py --write)");
                }
            }
        }
        var lines = Read("i18n/en.json").EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetString()!);
        foreach (var (key, en) in lines)
        {
            keys.Add(key);
            foreach (var language in Languages)
            {
                if (!tables[language].TryGetValue(key, out var entry) || string.IsNullOrWhiteSpace(entry.Text))
                    problems.Add($"{key}: no {language} text in i18n/{language}.json");
                else if (entry.En != en) problems.Add($"{key}: the English changed since its {language} translation; translate it again");
                else
                {
                    texts++;
                    Same(en, entry.Text, $"{key} ({language})", problems);
                }
            }
        }
        foreach (var language in Languages)
            foreach (var unused in tables[language].Keys.Where(k => !keys.Contains(k)))
                problems.Add($"i18n/{language}.json: {unused} translates nothing (gone or renamed)");
        if (problems.Count > 0)
            throw new InvalidOperationException($"{problems.Count} translation problem(s):\n  " + string.Join("\n  ", problems.Take(60)));
        Console.WriteLine($"Translations: {blocks} blocks and {lines.Count} code lines, {texts / Languages.Length} texts in each of fr, de.");
    }

}
