using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Kiln;
using Kiln.Testing;
using Assert = Kiln.Testing.Assert;

namespace MoreSpells;

public sealed class SpellMenuTests
{
    [KilnTest]
    public void Each_spell_has_one_school_heading_with_its_charges_beside_its_Eternal()
    {
        Assert.Equal(11, SpellMenu.Schools.Length, "headings");
        Assert.Equal(11, SpellMenu.Schools.Select(s => s.Heading).Distinct().Count(), "distinct headings");
        var spells = SpellMenu.Schools.SelectMany(s => s.Spells).ToList();
        Assert.Equal(66, spells.Count, "spells under a heading");
        Assert.Equal(66, spells.Distinct().Count(), "each spell under one heading only");
        Assert.True(SpellMenu.Schools.All(s => s.Spells.Length > 0), "no empty heading");

        // fake ids: the charges' recipe, then the Eternal's; one Eternal missing; one heading with nothing left
        var ids = new Dictionary<string, uint>();
        uint next = 1;
        foreach (var spell in spells)
        {
            ids[$"more-spells.{spell}.recipe"] = next++;
            ids[$"more-spells.{spell}-eternal.recipe"] = next++;
        }
        ids.Remove("more-spells.web-eternal.recipe");
        foreach (var spell in SpellMenu.Schools.Single(s => s.Heading == "Martial").Spells)
        {
            ids.Remove($"more-spells.{spell}.recipe");
            ids.Remove($"more-spells.{spell}-eternal.recipe");
        }
        var headings = SpellMenu.Recipes(name => ids.TryGetValue(name, out var id) ? id : null);
        Assert.Equal(10, headings.Count, "a heading without recipes is skipped");
        Assert.True(headings.All(h => h.Heading != "Martial"), "Martial has nothing left");
        Assert.Equal("Core Spells", headings[0].Heading, "the README's order");
        Assert.True(headings[0].Recipes.SequenceEqual(new uint[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10 }), "charges, then the Eternal, per spell");
        var conjuration = headings.Single(h => h.Heading == "Conjuration").Recipes;
        Assert.Equal(11, conjuration.Length, "six spells, Web's Eternal missing");
        Assert.True(conjuration.Contains(ids["more-spells.web.recipe"]), "Web's charges stay");
        Assert.Equal(131 - 6, headings.Sum(h => h.Recipes.Length), "every other recipe once");
    }

    /// <summary>Offline only (tests/Program.cs passes the ammo spells blocks/ and content/core.json define): each has a heading, and
    /// each spell a heading names is one of them, so its recipe names resolve.</summary>
    public static void Headings_hold_every_spell_the_mod_defines(IEnumerable<string> spells)
    {
        var defined = spells.ToHashSet();
        var listed = SpellMenu.Schools.SelectMany(s => s.Spells).ToHashSet();
        Assert.True(defined.SetEquals(listed), $"without a heading: {string.Join(", ", defined.Except(listed))}; "
            + $"under a heading but not defined: {string.Join(", ", listed.Except(defined))}");
    }

    /// <summary>Offline only (tests/Program.cs passes README.md): the headings and their spells follow the README's spell tables.</summary>
    public static void Headings_follow_the_README(string readme)
    {
        var spells = readme[readme.IndexOf("\n## Spells", StringComparison.Ordinal)..];
        spells = spells[..spells.IndexOf("\n## ", 1, StringComparison.Ordinal)];
        var sections = new List<(string Name, List<string> Spells)>();
        foreach (var line in spells.Split('\n'))
        {
            if (line.StartsWith("### ", StringComparison.Ordinal)) sections.Add((line[4..].Trim(), []));
            else if (sections.Count > 0 && line.StartsWith("| ", StringComparison.Ordinal) && !line.StartsWith("| Spell", StringComparison.Ordinal)
                && !line.StartsWith("| ---", StringComparison.Ordinal))
            {
                var name = line.Split('|')[1].Trim().Replace("'", "").Replace("’", "");
                sections[^1].Spells.Add(Regex.Replace(name.ToLowerInvariant(), "[^a-z0-9]+", "-").Trim('-'));
            }
        }
        Assert.Equal(SpellMenu.Schools.Length, sections.Count, "README spell groups");
        for (var i = 0; i < sections.Count; i++)
        {
            var (heading, keys) = SpellMenu.Schools[i];
            Assert.True(heading == sections[i].Name || heading == sections[i].Name + " Spells", $"heading {i}: {heading} for README's {sections[i].Name}");
            Assert.True(keys.SequenceEqual(sections[i].Spells), $"{heading}: {string.Join(", ", keys)} for README's {string.Join(", ", sections[i].Spells)}");
        }
    }

    [KilnTest]
    public void Every_school_heading_names_the_registered_charge_and_Eternal_recipes()
    {
        if (!Content.Available || !Content.Ready) { Assert.Skip("no content registry here"); return; }
        var loot = new HashSet<string>();
        for (var tier = 1; tier <= 7; tier++)
            if (Blocks.Find($"treasure-t{tier}", "more-spells") is LootTableHandle table)
                foreach (var entry in table.Block.Entries) loot.Add(entry.Item.Value["more-spells.".Length..]);
        Assert.True(loot.SetEquals(SpellMenu.Schools.SelectMany(s => s.Spells)), "the headings hold every spell found as loot");
        var headings = SpellMenu.Recipes(name => Content.Recipes.Get(name)?.Id);
        Assert.Equal(11, headings.Count, "headings");
        Assert.Equal(132, headings.Sum(h => h.Recipes.Length), "a charge and an Eternal recipe per spell");
        Assert.Equal(132, headings.SelectMany(h => h.Recipes).Distinct().Count(), "distinct recipe ids");
    }
}
