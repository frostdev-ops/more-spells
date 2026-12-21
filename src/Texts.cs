// SPDX-License-Identifier: MIT
// What More Spells says, in each player's language (0.3.0): English, French and German.
//   - English: the lines of the code in i18n/en.json (chat, the /spells guide, the crafting menu); the blocks' own names and descriptions.
//   - French and German: i18n/fr.json and i18n/de.json, one table per language, per key the English it translates ("en") and the
//     translation ("text"). tools/translations.py writes the blocks' entries into each block's "texts" map (Kiln then shows the item, the
//     tooltip, the buff bar and the perk line in the game's language); the code reads its own entries here. The three files are embedded
//     in MoreSpells.dll (MoreSpells.csproj), so a dedicated server has them too.
// A chat line goes out in the language of the player it is for (Players.LanguageOf, Kiln 0.2.0-dev.33.23): French or German when that
// player's game shows one of them, English otherwise and when Kiln can't tell (the console, an older Kiln client, the first seconds after
// joining). A translation whose English changed since it was made is not used, so a line never says what the English no longer says;
// tools/translations.py and tests/Translations.cs name it until it is translated again.
using System.Globalization;
using System.Text.Json;
using Kiln;

namespace MoreSpells;

/// <summary>The mod's lines in English, French and German.</summary>
internal static class Texts
{
    internal const string En = "en", Fr = "fr", De = "de";

    /// <summary>The languages with a table of their own.</summary>
    internal static readonly string[] Translated = [Fr, De];

    private static readonly Lazy<IReadOnlyDictionary<string, string>> English = new(() => Read<string>("en"));
    private static readonly Lazy<IReadOnlyDictionary<string, Entry>> French = new(() => Read<Entry>(Fr));
    private static readonly Lazy<IReadOnlyDictionary<string, Entry>> German = new(() => Read<Entry>(De));

    /// <summary>A translation: the English it was made from and the text.</summary>
    internal sealed record Entry(string En, string Text);

    /// <summary>"fr" or "de" when a game language key is French or German ("fr-fr", "de-DE", "de_at", "fr"); "en" for any other
    /// language and for null.</summary>
    internal static string LanguageFor(string? gameLanguage)
    {
        var key = (gameLanguage ?? "").Trim().Replace('_', '-').ToLowerInvariant();
        var dash = key.IndexOf('-');
        var primary = dash < 0 ? key : key[..dash];
        return primary is Fr or De ? primary : En;
    }

    /// <summary>The language of <paramref name="player"/>'s game as Kiln reports it (<c>"de-de"</c>), or null. Never throws.</summary>
    internal static string? GameLanguageOf(EntityId player)
    {
        try { return player.IsNone || !Players.Available ? null : Players.LanguageOf(player); }
        catch (Exception) { return null; }
    }

    /// <summary>The language to answer <paramref name="player"/> in: <see cref="LanguageFor"/> of their game's language.</summary>
    internal static string LanguageOf(EntityId player) => LanguageFor(GameLanguageOf(player));

    /// <summary>The code's English lines (i18n/en.json) by key.</summary>
    internal static IReadOnlyDictionary<string, string> EnglishLines => English.Value;

    /// <summary>The table of a translated language (i18n/fr.json, de.json): every translation, the blocks' and the code's.</summary>
    internal static IReadOnlyDictionary<string, Entry> Table(string language) => language switch
    {
        Fr => French.Value,
        De => German.Value,
        _ => throw new ArgumentOutOfRangeException(nameof(language), language, "no table for this language"),
    };

    /// <summary>The line <paramref name="key"/> in <paramref name="language"/> (<see cref="LanguageFor"/>), its <c>{0}</c>, <c>{1}</c>
    /// filled with <paramref name="args"/>. English when the language has no current translation of it; the key itself when nothing
    /// has it (a mistake the tests catch).</summary>
    internal static string Get(string language, string key, params object?[] args)
    {
        var text = Translation(language, key) ?? EnglishOf(key) ?? key;
        if (args.Length == 0) return text;
        try
        {
            return string.Format(CultureInfo.InvariantCulture, text, args);
        }
        catch (FormatException)
        {
            // a stray brace in a translation: the English line instead of an exception in chat
            var english = EnglishOf(key) ?? key;
            try { return string.Format(CultureInfo.InvariantCulture, english, args); }
            catch (FormatException) { return english; }
        }
    }

    /// <summary>A spell's name (its block's "name", or "Eternal ..." for <c>spell</c> + "/eternal") in <paramref name="language"/>, or
    /// <paramref name="english"/> when there is no translation of it.</summary>
    internal static string SpellName(string language, string spell, string english) =>
        Translation(language, $"spells/{spell}/name") ?? english;

    /// <summary>The line <paramref name="key"/> in every language, for the game's menus (which show the player's own).</summary>
    internal static UiText Ui(string key) => UiText.Of((En, Get(En, key)), (Fr, Get(Fr, key)), (De, Get(De, key)));

    /// <summary>The current translation of <paramref name="key"/>, or null: none, an empty one, or one of an English that changed.</summary>
    internal static string? Translation(string language, string key)
    {
        if (language is not (Fr or De) || !Table(language).TryGetValue(key, out var entry) || string.IsNullOrWhiteSpace(entry.Text))
            return null;
        return EnglishLines.TryGetValue(key, out var en) && en != entry.En ? null : entry.Text;
    }

    private static string? EnglishOf(string key) =>
        EnglishLines.TryGetValue(key, out var en) ? en : French.Value.TryGetValue(key, out var fr) ? fr.En : null;

    private static IReadOnlyDictionary<string, T> Read<T>(string language)
    {
        var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
        using var stream = typeof(Texts).Assembly.GetManifestResourceStream($"i18n/{language}.json");
        if (stream == null) return new Dictionary<string, T>();
        return JsonSerializer.Deserialize<Dictionary<string, T>>(stream, options) ?? new Dictionary<string, T>();
    }
}

/// <summary>A chat line: a key of i18n/en.json and what fills its <c>{0}</c> (an error's own words, which stay as they are).</summary>
internal readonly record struct ChatLine(string Key, string? Detail = null)
{
    /// <summary>The line in <paramref name="language"/>.</summary>
    internal string In(string language) => Detail is null ? Texts.Get(language, Key) : Texts.Get(language, Key, Detail);
}
