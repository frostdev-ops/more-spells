// SPDX-License-Identifier: MIT
using System;
using System.Collections.Generic;
using System.Linq;
using Kiln;

namespace MoreSpells;

/// <summary>
/// The Alchemist lists the spells under one heading per school, the README's spell groups, in its Ammo tab beside the game's own spell
/// headings. Each spell's charges sit next to its Eternal. Without this, each recipe follows the game item it copies: most Eternals
/// (from the Fireball Eternal) went under Fire, most charges (from the Ice Bolt) under Ice, the beams under Special (0.2.3, a player
/// report). Kiln 32.38 gives a mod's own tab one unnamed list, so the headings go into the game's Ammo tab. Client only: the game's
/// menu draws them the next time it is opened.
/// </summary>
internal static class SpellMenu
{
    /// <summary>The Alchemist's crafting menu (NPC_Crafter_Alchemist01).</summary>
    internal const uint Alchemist = 0xc86873f9;

    /// <summary>The Ammo tab's index in the Alchemist's menu. The game's order is Supplies, Ammo, Production place, ... (CraftingGroups.Alchemist).</summary>
    internal const int AmmoTab = 1;

    /// <summary>The headings in the menu's order and the spells under each, as the README's spell tables group them.</summary>
    internal static readonly (string Heading, string[] Spells)[] Schools =
    [
        ("Core Spells", ["fire-breath", "ice-beam", "meteor", "drain-life", "blink"]),
        ("Evocation", ["ray-of-frost", "thunderclap", "frost-shard", "burning-hands", "thunderwave", "faerie-fire", "shatter",
            "lightning-bolt", "ice-storm", "cone-of-cold", "prismatic-spray", "sunburst"]),
        ("Greater Evocation", ["magic-missile", "eldritch-blast", "scorching-ray", "moonbeam", "flaming-sphere", "call-lightning",
            "wall-of-fire", "meteor-swarm"]),
        ("Conjuration", ["goodberry", "web", "spike-growth", "stinking-cloud", "spiritual-weapon", "word-of-recall"]),
        ("Greater Conjuration", ["shape-earth", "conjure-animals", "cloudkill", "blade-barrier", "dimension-door", "earthquake"]),
        ("Abjuration", ["mage-armor", "elemental-ward", "lesser-restoration", "spirit-guardians", "greater-invisibility"]),
        ("Greater Abjuration", ["false-life", "armor-of-agathys"]),
        ("Healing", ["healing-word", "bless", "healing-grove", "mass-healing-word", "mass-cure-wounds"]),
        ("Martial", ["hunters-mark", "searing-strike", "thunder-strike"]),
        ("Necromancy", ["chill-touch", "heat-metal", "void-hunger", "disintegrate", "circle-of-death"]),
        ("Transmutation", ["light", "longstrider", "feather-fall", "thorn-lash", "gust-of-wind", "slow", "haste", "hold-person", "fly"]),
    ];

    private static readonly object Gate = new();
    private static readonly List<CraftingMenuAddition> Placed = [];
    private static string _placedKey = "";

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
                _placedKey = key;
                foreach (var (heading, recipes) in headings)
                    if (Ui.Crafting.AddSubcategory(Alchemist, AmmoTab, heading, recipes) is { } addition) Placed.Add(addition);
                log.Info($"more-spells: {Placed.Count} of {headings.Count} spell school headings in the Alchemist's Ammo tab"
                    + (Placed.Count < headings.Count ? " (Kiln's log says why the rest were refused; those spells stay under the game's headings)" : ""));
            }
        }
        catch (Exception ex)
        {
            log.Warn($"more-spells: the Alchemist keeps the spells under the game's headings ({ex.Message})");
        }
    }
}
