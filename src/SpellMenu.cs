// SPDX-License-Identifier: MIT
using System;
using System.Collections.Generic;
using System.Linq;
using Kiln;

namespace MoreSpells;

/// <summary>
/// The Alchemist lists the spells under one heading per school, the README's spell groups, in its Ammo tab after the game's own
/// headings. Each spell's charges sit just before its Eternal. Without this, each recipe follows the game item it copies: most Eternals
/// (from the Fireball Eternal) went under Fire, most charges (from the Ice Bolt) under Ice, the beams under Special (0.2.3, a player
/// report). Kiln 32.38 gives a mod's own tab one unnamed list, so the headings go into the game's Ammo tab. A recipe in a Kiln
/// subcategory leaves the place kiln.content picked for it. Client only: the game's menu shows the headings the next time it is opened,
/// and only those with a recipe the player can see.
/// </summary>
internal static class SpellMenu
{
    /// <summary>The Alchemist's crafting menu (NPC_Crafter_Alchemist01).</summary>
    internal const uint Alchemist = 0xc86873f9;

    /// <summary>The Ammo tab's index among the Alchemist's own tabs, which Kiln counts in the game's data order: Supplies, Ammo,
    /// Production place, ... (CraftingGroups.Alchemist lists them in that order). Checked against the game's menu data
    /// (FbUiBundle menu.crafting.recipes, 2026-12): tab 1 is Ammo (a9502a9d-...), with 8 subcategories (an empty unnamed one, then
    /// Fire, Heal, Ice, Lightning, Poison, Special, Throwables), so the 11 headings make 19 of the 30 a tab may hold (28 on older
    /// builds). Kiln 32.38 has no API that finds a tab by its GUID. If a game update moved the tab, the headings would go into the tab
    /// that has this index (Kiln puts an index past the last tab on the last one): the recipes stay listed and craftable.</summary>
    internal const int AmmoTab = 1;

    /// <summary>The headings in the menu's order and the spells under each, as the README's spell tables group them.</summary>
    internal static readonly (string Heading, string[] Spells)[] Schools =
    [
        ("Core Spells", ["fire-breath", "ice-beam", "meteor", "drain-life", "blink"]),
        ("Evocation", ["ray-of-frost", "thunderclap", "frost-shard", "drenching-orb", "burning-hands", "thunderwave", "faerie-fire", "shatter",
            "lightning-bolt", "ice-storm", "cone-of-cold", "prismatic-spray", "sunburst"]),
        ("Greater Evocation", ["magic-missile", "frost-darts", "fire-darts", "shocking-darts", "venom-darts", "eldritch-blast",
            "scorching-ray", "moonbeam", "flaming-sphere", "call-lightning", "wall-of-fire", "meteor-swarm"]),
        ("Conjuration", ["goodberry", "web", "spike-growth", "stinking-cloud", "spiritual-weapon", "word-of-recall"]),
        ("Greater Conjuration", ["shape-earth", "conjure-animals", "cloudkill", "blade-barrier", "dimension-door", "earthquake"]),
        ("Abjuration", ["mage-armor", "elemental-ward", "lesser-restoration", "spirit-guardians", "warding-circle",
            "greater-invisibility"]),
        ("Greater Abjuration", ["false-life", "armor-of-agathys"]),
        ("Healing", ["healing-word", "bless", "healing-grove", "resurrection", "mass-healing-word", "mass-cure-wounds"]),
        ("Martial", ["hunters-mark", "searing-strike", "thunder-strike"]),
        ("Necromancy", ["chill-touch", "heat-metal", "void-hunger", "disintegrate", "circle-of-death"]),
        ("Transmutation", ["light", "longstrider", "feather-fall", "thorn-lash", "gust-of-wind", "slow", "haste", "hold-person", "fly"]),
    ];

    private static readonly object Gate = new();
    private static readonly List<CraftingMenuAddition> Placed = [];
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
    internal static List<(string Heading, uint[] Recipes)> Recipes(Func<string, uint?> idOf)
    {
        var headings = new List<(string, uint[])>();
        foreach (var (heading, spells) in Schools)
        {
            var ids = new List<uint>();
            foreach (var spell in spells)
                foreach (var name in new[] { spell, spell + "-eternal" })
                    if (idOf($"more-spells.{name}.recipe") is uint id and not 0) ids.Add(id);
            if (ids.Count > 0) headings.Add((heading, ids.ToArray()));
        }
        return headings;
    }

    private static void Place(Logger log)
    {
        try
        {
            if (!Ui.Crafting.MenuAvailable || !Content.Ready || !Content.Available) return;
            var headings = Recipes(name => Content.Recipes.Get(name)?.Id);
            var key = string.Join(';', headings.Select(h => h.Heading + ':' + string.Join(',', h.Recipes)));
            lock (Gate)
            {
                if (key == _placedKey) return;   // the same recipes as last time: the headings are already there
                foreach (var addition in Placed) addition.Dispose();
                Placed.Clear();
                _placedKey = null;
                foreach (var (heading, recipes) in headings)
                    if (Ui.Crafting.AddSubcategory(Alchemist, AmmoTab, heading, recipes) is { } addition) Placed.Add(addition);
                _placedKey = key;
                // Kiln checks the tab's room when the menu next opens: a heading refused then is only in kiln.log (kiln.craftmenu)
                log.Info($"more-spells: {Placed.Count} of {headings.Count} spell school headings given to the Alchemist's Ammo tab; they show"
                    + " when its menu next opens. kiln.log names any heading Kiln or the menu refused; its spells stay under the game's headings.");
            }
        }
        catch (Exception ex)
        {
            log.Warn($"more-spells: the Alchemist keeps the spells under the game's headings ({ex.Message})");
        }
    }
}
