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
        Assert.Equal(73, spells.Count, "spells under a heading");
        Assert.Equal(73, spells.Distinct().Count(), "each spell under one heading only");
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
        Assert.True(headings.All(h => h.School.Heading != "Martial"), "Martial has nothing left");
        Assert.Equal("Core Spells", headings[0].School.Heading, "the README's order");
        Assert.True(headings[0].Recipes.SequenceEqual(new uint[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10 }), "charges, then the Eternal, per spell");
        var conjuration = headings.Single(h => h.School.Heading == "Conjuration").Recipes;
        Assert.Equal(11, conjuration.Length, "six spells, Web's Eternal missing");
        Assert.True(conjuration.Contains(ids["more-spells.web.recipe"]), "Web's charges stay");
        Assert.Equal(145 - 6, headings.Sum(h => h.Recipes.Length), "every other recipe once");
    }

    /// <summary>0.3.0 (Kiln 33.23): the headings go into a "Spells" tab of the mod's own, in the README's order, each with its recipes; the
    /// tab and each heading are named in English, French and German. With no room for the tab, they go into the Ammo tab as before.</summary>
    [KilnTest]
    public void The_headings_go_into_a_Spells_tab_named_in_each_language()
    {
        uint next = 1;
        var headings = SpellMenu.Schools.Select(s => (s, s.Spells.SelectMany(_ => new[] { next++, next++ }).ToArray())).ToList();
        var menu = new Menu(room: true);
        Assert.Equal("Spells", SpellMenu.Lay(headings, menu, () => throw new InvalidOperationException("no fallback with a tab")), "the tab");
        Assert.Equal(1, menu.Tabs.Count, "one tab");
        Assert.Equal("Spells", menu.Tabs[0].For("en-us"), "English");
        Assert.Equal("Sorts", menu.Tabs[0].For("fr-fr"), "French");
        Assert.Equal("Zauber", menu.Tabs[0].For("de-de"), "German");
        Assert.Equal("Spells", menu.Tabs[0].For("pl-pl"), "another language: English");
        Assert.Equal(11, menu.Added.Count, "a heading per school");
        Assert.True(menu.Added.All(a => a.Where == "tab"), "all in the mod's tab");
        Assert.True(menu.Added.Select(a => a.Label.For("en")).SequenceEqual(SpellMenu.Schools.Select(s => s.Heading)), "the README's order");
        Assert.True(menu.Added.Select(a => a.Recipes).SequenceEqual(headings.Select(h => h.Item2)), "each with its recipes");
        foreach (var language in Texts.Translated)
            foreach (var school in SpellMenu.Schools)
                Assert.True(Texts.Translation(language, "menu/" + school.Key) is { Length: > 0 }, $"{school.Heading} in {language}");
        Assert.Equal("Nécromancie", menu.Added[9].Label.For("fr-fr"), "Necromancy in French");
        Assert.Equal("Bannmagie", menu.Added[5].Label.For("de-de"), "Abjuration in German");

        var full = new Menu(room: false);
        Assert.Equal("tab 3", SpellMenu.Lay(headings, full, () => 3), "no room: the fallback");
        Assert.Equal(0, full.Tabs.Count, "no tab");
        Assert.True(full.Added.Count == 11 && full.Added.All(a => a.Where == "3"), "every heading in the Ammo tab");

        // a tab Kiln gave but whose headings it all refused: taken back, no empty tab, and the headings go to the Ammo tab once each
        var refused = new Menu(room: true, headingsInTab: false);
        Assert.Equal("tab 1", SpellMenu.Lay(headings, refused, () => 1), "headings refused in the tab: the fallback");
        Assert.Equal(0, refused.Tabs.Count, "the empty tab is taken back");
        Assert.True(refused.Added.Count == 11 && refused.Added.All(a => a.Where == "1"), "every heading once, in the Ammo tab");
    }

    private sealed class Menu(bool room, bool headingsInTab = true) : SpellMenu.IMenu
    {
        public readonly List<UiText> Tabs = [];
        public readonly List<(string Where, UiText Label, uint[] Recipes)> Added = [];

        public object? AddTab(UiText label)
        {
            if (!room) return null;
            Tabs.Add(label);
            return label;
        }

        public bool AddTo(object tab, UiText label, uint[] recipes)
        {
            if (!headingsInTab) return false;
            Added.Add((Tabs.Contains(tab) ? "tab" : "?", label, recipes));
            return true;
        }

        public void Remove(object tab) => Tabs.Remove((UiText)tab);
        public void AddAt(int tab, UiText label, uint[] recipes) => Added.Add((tab.ToString(), label, recipes));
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
            var (heading, keys) = (SpellMenu.Schools[i].Heading, SpellMenu.Schools[i].Spells);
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
        Assert.Equal(146, headings.Sum(h => h.Recipes.Length), "a charge and an Eternal recipe per spell");
        Assert.Equal(146, headings.SelectMany(h => h.Recipes).Distinct().Count(), "distinct recipe ids");
    }
}
