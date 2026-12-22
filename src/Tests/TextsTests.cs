using System;
using System.Linq;
using System.Text.RegularExpressions;
using Kiln.Testing;
using Assert = Kiln.Testing.Assert;

namespace MoreSpells;

/// <summary>0.3.0: what the mod says goes out in each player's language (src/Texts.cs). tests/Translations.cs checks the blocks' texts.</summary>
public sealed class TextsTests
{
    /// <summary>French or German by the language part of the player's game language; English for any other and when Kiln can't tell
    /// (null: the console, an older Kiln client, the first seconds after joining).</summary>
    [KilnTest]
    public void Chat_lines_go_out_in_the_players_language()
    {
        foreach (var (game, expected) in new[] { ("fr-fr", "fr"), ("fr-CA", "fr"), ("de-de", "de"), ("de_AT", "de"), ("DE", "de"), ("en-us", "en"),
                     ("pt-br", "en"), ("frx", "en"), ("", "en"), (null, "en") })
            Assert.Equal(expected, Texts.LanguageFor(game), game ?? "null");
        Assert.Equal("Votre charge vous est rendue.", Texts.Get(Texts.Fr, "chat/refunded"), "a French line");
        Assert.Equal("T3 · Beutestufe 15–20 · Feuerwand", Texts.Get(Texts.De, "guide/tier", 3, "15–20", "Feuerwand"), "a German line, filled");
        Assert.Equal("T3 · Loot level 15–20 · Wall of Fire", Texts.Get(Texts.En, "guide/tier", 3, "15–20", "Wall of Fire"), "English");
        Assert.Equal("Your charge came back.", Texts.Get("pt", "chat/refunded"), "a language without a table: English");
        Assert.Equal("Fliegen", Texts.SpellName(Texts.De, "fly", "Fly"), "a spell's name");
        Assert.Equal("Vol éternel", Texts.SpellName(Texts.Fr, "fly/eternal", "Eternal Fly"), "an Eternal's name");
        Assert.Equal("Fly", Texts.SpellName(Texts.En, "fly", "Fly"), "English names stay the blocks'");
    }

    /// <summary>The /spells guide finds a spell by its name in any of the three languages, the Eternal's name too, with or without accents.</summary>
    [KilnTest]
    public void The_guide_finds_a_spell_by_its_name_in_each_language()
    {
        Assert.Equal("froststrahl", SpellGuide.Normalize("Ewiger Froststrahl"), "German Eternal");
        Assert.Equal("rayon de givre", SpellGuide.Normalize("Rayon de givre éternel"), "French Eternal");
        Assert.Equal("eclair", SpellGuide.Normalize("Éclair"), "accents");
        Assert.Equal("wort der ruckkehr", SpellGuide.Normalize("Wort der Rückkehr"), "umlauts");
        Assert.Equal("aaaceeeeiioouuu ss oe ae", SpellGuide.Normalize("ÀÂÄÇÈÉÊËÎÏÔÖÙÛÜ ß Œ Æ"), "every accented letter of the two languages");
        Assert.Equal("aaaceeeeiioouuu ss oe ae", SpellGuide.Normalize("àâäçèéêëîïôöùûü ß œ æ"), "and the small ones");
        Assert.Equal("eclair", SpellGuide.Normalize("e\u0301clair"), "an accent typed as a character of its own");
        Assert.Equal(SpellGuide.Normalize(Texts.Get(Texts.Fr, "guide/example")),
            SpellGuide.Normalize(Texts.SpellName(Texts.Fr, "hold-person", "Hold Person")), "the French example names a spell");
        Assert.Equal(SpellGuide.Normalize("Fléchettes de givre"), SpellGuide.Normalize("Flechettes de givre éternelles"), "French plural Eternal");
        Assert.Equal("ewige", SpellGuide.Normalize("Ewige"), "the Eternal word alone is no name to strip");
        Assert.Equal(SpellGuide.Normalize(Texts.Get(Texts.De, "guide/example")),
            SpellGuide.Normalize(Texts.SpellName(Texts.De, "hold-person", "Hold Person")), "the German example names a spell");
    }

    /// <summary>Every line of the code (i18n/en.json, embedded in the DLL) has a current French and German one with its placeholders.</summary>
    [KilnTest]
    public void Every_line_of_the_code_has_its_French_and_German()
    {
        Assert.True(Texts.EnglishLines.Count >= 60, $"the English lines are in the DLL ({Texts.EnglishLines.Count})");
        foreach (var language in Texts.Translated)
            foreach (var (key, english) in Texts.EnglishLines)
            {
                var text = Texts.Translation(language, key);
                Assert.True(text is { Length: > 0 }, $"{key} in {language}");
                Assert.Equal(Placeholders(english), Placeholders(text!), $"{key} in {language}: placeholders");
            }
    }

    private static string Placeholders(string text) =>
        string.Join(" ", Regex.Matches(text, @"\{\d+\}").Select(m => m.Value).Order(StringComparer.Ordinal));
}
