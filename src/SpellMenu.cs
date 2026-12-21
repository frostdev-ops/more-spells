// SPDX-License-Identifier: MIT
using System;
using System.Collections.Generic;
using System.Linq;
using Kiln;

namespace MoreSpells;

/// <summary>
/// The Alchemist's crafting menu has a tab of its own for the spells, "Spells", with one heading per school, the README's spell groups, and
/// each spell's charges just before its Eternal (0.3.0). Without this, each recipe follows the game item it copies: most Eternals (from the
/// Fireball Eternal) went under Fire, most charges (from the Ice Bolt) under Ice, the beams under Special (0.2.3, a player report). Before
/// Kiln 0.2.0-dev.33.23 a mod's tab had one unnamed list, so 0.2.3 put the headings into the game's Ammo tab; Kiln 33.23 gives a mod's tab
/// headings (<see cref="Ui.Crafting.AddSubcategoryTo"/>), and the tab with no recipes of its own shows only them. The tab and the headings
/// are named in English, French and German (the menu shows the player's game language). A recipe in a Kiln subcategory leaves the place
/// kiln.content picked for it. Client only: the game's menu shows the tab the next time it is opened, and only the headings with a recipe
/// the player can see. When the Alchemist has no room for another tab (other mods took it), the headings go into the Ammo tab as before.
/// </summary>
internal static class SpellMenu
{
    /// <summary>The Alchemist's crafting menu (NPC_Crafter_Alchemist01).</summary>
    internal const uint Alchemist = 0xc86873f9;

    /// <summary>The game's tab whose icon the Spells tab shows: Ammo, where the game's own spells are (the menu counts the Alchemist's
    /// tabs in the game's data order: Supplies, Ammo, Production place, ...; FbUiBundle menu.crafting.recipes, 2026-12: tab 1 is Ammo,
    /// a9502a9d-...). Also where the headings go when there is no room for the tab. Both find it by its GUID once the menu is up
    /// (<see cref="AmmoIndex"/>); this index is the stand-in until then.</summary>
    internal const int AmmoTab = 1;

    /// <summary>A heading: its key in i18n/en.json (<c>menu/</c> + Key) and the spells under it, in the menu's order.</summary>
    internal sealed record School(string Key, string[] Spells)
    {
        /// <summary>The heading in English (i18n/en.json).</summary>
        internal string Heading => Texts.Get(Texts.En, "menu/" + Key);
        /// <summary>The heading in every language the mod has.</summary>
        internal UiText Label => Texts.Ui("menu/" + Key);
    }

    /// <summary>The tab's label in every language the mod has.</summary>
    internal static UiText TabLabel => Texts.Ui("menu/tab");

    /// <summary>The headings in the menu's order and the spells under each, as the README's spell tables group them.</summary>
    internal static readonly School[] Schools =
    [
        new("core-spells", ["fire-breath", "ice-beam", "meteor", "drain-life", "blink"]),
        new("evocation", ["ray-of-frost", "thunderclap", "frost-shard", "drenching-orb", "burning-hands", "thunderwave", "faerie-fire", "shatter",
            "lightning-bolt", "ice-storm", "cone-of-cold", "prismatic-spray", "sunburst"]),
        new("greater-evocation", ["magic-missile", "frost-darts", "fire-darts", "shocking-darts", "venom-darts", "eldritch-blast",
            "scorching-ray", "moonbeam", "flaming-sphere", "call-lightning", "wall-of-fire", "meteor-swarm"]),
        new("conjuration", ["goodberry", "web", "spike-growth", "stinking-cloud", "spiritual-weapon", "word-of-recall"]),
        new("greater-conjuration", ["shape-earth", "conjure-animals", "cloudkill", "blade-barrier", "dimension-door", "earthquake"]),
        new("abjuration", ["mage-armor", "elemental-ward", "lesser-restoration", "spirit-guardians", "warding-circle",
            "greater-invisibility"]),
        new("greater-abjuration", ["false-life", "armor-of-agathys"]),
        new("healing", ["healing-word", "bless", "healing-grove", "resurrection", "mass-healing-word", "mass-cure-wounds"]),
        new("martial", ["hunters-mark", "searing-strike", "thunder-strike"]),
        new("necromancy", ["chill-touch", "heat-metal", "void-hunger", "disintegrate", "circle-of-death"]),
        new("transmutation", ["light", "longstrider", "feather-fall", "thorn-lash", "gust-of-wind", "slow", "haste", "hold-person", "fly"]),
    ];

    private static readonly object Gate = new();
    private static readonly List<CraftingMenuAddition> Placed = [];   // the headings, then the tab
    private static string? _placedKey;   // the recipes Placed holds; null: none yet, or a placement that threw half-way

    internal static void Register(Mod mod)
    {
        if (!Client.Available || !Client.IsClient) return;   // a dedicated server has no crafting menu
        var log = mod.Context.Log;
        try
        {
            Events.On<ContentReadyEvent>(_ => Place(log));
        }
        catch (Exception ex)
        {
            log.Warn($"more-spells: the Alchemist keeps the spells under the game's headings (content loads are not reported: {ex.Message})");
            return;
        }
        mod.Context.Scheduler.Post(() => Place(log));   // a world already loaded (a reload); ContentReady does it at each load
    }

    /// <summary>Each heading with its recipe ids: per spell the charges' recipe, then the Eternal's. A recipe <paramref name="idOf"/>
    /// can't find (a server pack removed it) is left out, and a heading with none is skipped.</summary>
    internal static List<(School School, uint[] Recipes)> Recipes(Func<string, uint?> idOf)
    {
        var headings = new List<(School, uint[])>();
        foreach (var school in Schools)
        {
            var ids = new List<uint>();
            foreach (var spell in school.Spells)
                foreach (var name in new[] { spell, spell + "-eternal" })
                    if (idOf($"more-spells.{name}.recipe") is uint id and not 0) ids.Add(id);
            if (ids.Count > 0) headings.Add((school, ids.ToArray()));
        }
        return headings;
    }

    /// <summary>The menu as <see cref="Place"/> lays it out: the Spells tab with one heading per school, or, without the tab,
    /// the headings in the tab <paramref name="fallbackTab"/>. A tab that took no heading at all (Kiln refused each) is taken back, so no
    /// empty tab stays, and the headings go to the fallback. Returns where they went: "Spells" or the fallback's index. Separate from
    /// the game's menu so a test can run it with a stand-in.</summary>
    internal static string Lay(IReadOnlyList<(School School, uint[] Recipes)> headings, IMenu menu, Func<int> fallbackTab)
    {
        if (menu.AddTab(TabLabel) is { } tab)
        {
            var placed = 0;
            foreach (var (school, recipes) in headings)
                if (menu.AddTo(tab, school.Label, recipes)) placed++;
            if (placed > 0) return "Spells";
            menu.Remove(tab);
        }
        var index = fallbackTab();
        foreach (var (school, recipes) in headings) menu.AddAt(index, school.Label, recipes);
        return $"tab {index}";
    }

    /// <summary>The calls <see cref="Lay"/> makes on the game's menu.</summary>
    internal interface IMenu
    {
        /// <summary><see cref="Ui.Crafting.AddTab"/> at the Alchemist, no recipes of its own; null when it has no room.</summary>
        object? AddTab(UiText label);
        /// <summary><see cref="Ui.Crafting.AddSubcategoryTo"/>; false when Kiln refused it.</summary>
        bool AddTo(object tab, UiText label, uint[] recipes);
        /// <summary>Takes back a tab <see cref="AddTab"/> gave.</summary>
        void Remove(object tab);
        /// <summary><see cref="Ui.Crafting.AddSubcategory"/> at the Alchemist.</summary>
        void AddAt(int tab, UiText label, uint[] recipes);
    }

    // The game's menu: what it adds goes into Placed, the tab last, so the headings go first when they are taken back.
    private sealed class GameMenu : IMenu
    {
        private CraftingMenuAddition? _tab;

        public object? AddTab(UiText label) =>
            _tab = Ui.Crafting.AddTab(Alchemist, label, [], iconFromTab: AmmoIndex());

        public bool AddTo(object tab, UiText label, uint[] recipes)
        {
            if (Ui.Crafting.AddSubcategoryTo((CraftingMenuAddition)tab, label, recipes) is not { } addition) return false;
            Placed.Add(addition);
            return true;
        }

        public void Remove(object tab)
        {
            ((CraftingMenuAddition)tab).Dispose();
            if (ReferenceEquals(tab, _tab)) _tab = null;
        }

        public void AddAt(int tab, UiText label, uint[] recipes)
        {
            if (Ui.Crafting.AddSubcategory(Alchemist, tab, label, recipes) is { } addition) Placed.Add(addition);
        }

        public void Done()
        {
            if (_tab != null) Placed.Add(_tab);
        }
    }

    // The Ammo tab's index as the menu shows it now, by its GUID (the game's tabs come first, so it is also the index iconFromTab takes);
    // AmmoTab while the menu isn't up.
    private static int AmmoIndex()
    {
        var ammo = CraftingGroupRef.Parse(CraftingGroups.Alchemist.Ammo).Group;
        return Ui.Crafting.Tabs(Alchemist).FirstOrDefault(t => t.IsGame && t.Group == ammo)?.Index ?? AmmoTab;
    }

    private static void Place(Logger log)
    {
        try
        {
            if (!Ui.Crafting.MenuAvailable || !Content.Ready || !Content.Available) return;
            var headings = Recipes(name => Content.Recipes.Get(name)?.Id);
            var key = string.Join(';', headings.Select(h => h.School.Key + ':' + string.Join(',', h.Recipes)));
            lock (Gate)
            {
                if (key == _placedKey) return;   // the same recipes as last time: the tab and its headings are already there
                foreach (var addition in Placed) addition.Dispose();
                Placed.Clear();
                _placedKey = null;
                if (headings.Count == 0) { _placedKey = key; return; }
                var menu = new GameMenu();
                string where;
                try { where = Lay(headings, menu, AmmoIndex); }
                finally { menu.Done(); }
                _placedKey = key;
                // Kiln checks the tab's room when the menu next opens: anything refused then is only in kiln.log (kiln.craftmenu)
                log.Info($"more-spells: {Placed.Count(p => !p.IsTab)} of {headings.Count} spell school headings given to the Alchemist ({where});"
                    + " they show when its menu next opens. kiln.log names any heading Kiln or the menu refused; its spells stay under the game's headings.");
            }
        }
        catch (Exception ex)
        {
            log.Warn($"more-spells: the Alchemist keeps the spells under the game's headings ({ex.Message})");
        }
    }
}
