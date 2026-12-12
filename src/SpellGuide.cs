// SPDX-License-Identifier: MIT
using System;
using System.Collections.Generic;
using System.Linq;
using Kiln;

namespace MoreSpells;

/// <summary>Read-only player guide. Use the registered recipes, including changes made by server packs.</summary>
internal sealed class SpellGuide
{
    private readonly HashSet<EntityId> _introduced = [];

    internal static void Register(Mod mod)
    {
        var guide = new SpellGuide();
        try
        {
            Commands.Register("spells", guide.Show, CommandPermission.Everyone, "[T1-T7 | spell name]",
                "Find spell charges and check both Alchemist recipes.");
        }
        catch (InvalidOperationException ex)
        {
            mod.Context.Log.Warn($"Spell guide unavailable: {ex.Message}");
            return;
        }
        if (!Items.ReceivedEventsAvailable) return;
        Events.On<PlayerLeftEvent>(e => guide._introduced.Remove(e.Player.Entity));
        Events.On<ItemsReceivedEvent>(guide.OnReceived);
    }

    // One private prompt when looting charges. Skip crafting, refunds and players who already know the command.
    private void OnReceived(ItemsReceivedEvent e)
    {
        if (e.Kind != ReceivedKind.Inventory || _introduced.Contains(e.Player) || !Chat.Available || !Items.Available) return;
        var key = Items.Get(e.Item)?.Name;
        // Only charge items have an Eternal recipe. Goodberries, for example, are food.
        if (key == null || !key.StartsWith("more-spells.", StringComparison.Ordinal)
            || !Content.Ready || !Content.Available || Content.Recipes.Get(key + "-eternal.recipe") == null) return;
        if (Chat.Tell(e.Player, $"Equip a staff to cast {e.DisplayName}. For both Alchemist recipes, type {Commands.Prefix}spells {e.DisplayName}."))
            _introduced.Add(e.Player);
    }

    private void Show(CommandContext c)
    {
        if (c.Source.IsPlayer) _introduced.Add(c.Source.Player);
        var command = Commands.Prefix + "spells";
        var query = string.Join(' ', c.Args).Trim();
        if (query.Length == 0)
        {
            c.Reply("Search treasure chests, fallen casters and mage sarcophagi in the Hollow Halls. Equip a staff to cast.");
            c.Reply("Craft charges at the Alchemist. Bring 20 charges and rare materials for the Eternal version.");
            c.Reply($"Try {command} T1 for a tier or {command} Hold Person for both recipes.");
            return;
        }
        if (!Content.Ready || !Items.Available)
        {
            c.Reply("Spell recipes are still loading. Try again once the world is ready.");
            return;
        }
        var search = Normalize(query);
        if (search.Length == 0)
        {
            c.Reply($"Try {command} T1 or {command} Hold Person.");
            return;
        }
        var matches = new List<(int Tier, string Key, string Name)>();
        for (int tier = 1; tier <= 7; tier++)
        {
            if (Blocks.Find($"treasure-t{tier}", "more-spells") is not LootTableHandle table) continue;
            foreach (var entry in table.Block.Entries)
            {
                var key = entry.Item.Value;
                if (!key.StartsWith("more-spells.", StringComparison.Ordinal)) continue;
                var spell = Normalize(key["more-spells.".Length..]);
                if (search != $"t{tier}" && !spell.Contains(search, StringComparison.Ordinal)) continue;
                var name = Items.Lookup(key)?.DisplayName ?? spell;
                matches.Add((tier, key, name));
            }
        }
        if (matches.Count == 0)
        {
            c.Reply($"No matching spell. Try {command} T1 through {command} T7 or part of a spell name.");
            return;
        }
        var match = matches.FirstOrDefault(s => Normalize(s.Name) == search);
        if (matches.Count == 1) match = matches[0];
        if (match.Key == null)
        {
            foreach (var group in matches.GroupBy(s => s.Tier))
                c.Reply($"T{group.Key} · Loot level {SpellLoot.Levels(group.Key)} · {string.Join(", ", group.Select(s => s.Name).Order())}");
            return;
        }
        var caster = Blocks.Find($"caster-t{match.Tier}", "more-spells") as LootTableHandle;
        var sources = caster?.Block.Entries.Any(e => e.Item.Value == match.Key) == true
            ? " Also drops from mages, banshees and necromancers." : "";
        c.Reply($"{match.Name} · T{match.Tier} · Loot level {SpellLoot.Levels(match.Tier)} · Search treasure chests and Hollow Halls mage sarcophagi.{sources}");
        c.Reply("Alchemist · " + Recipe(match.Key, "Charges"));
        c.Reply(Recipe(match.Key + "-eternal", "Eternal"));
    }

    internal static string Normalize(string text)
    {
        var name = text.ToLowerInvariant().Replace("’", "").Replace("'", "").Replace('-', ' ');
        return name.StartsWith("eternal ", StringComparison.Ordinal) ? name[8..].Trim() : name;
    }

    private static string Recipe(string key, string label)
    {
        if (!Content.Available) return $"{label} · Recipe data unavailable.";
        var recipe = Content.Recipes.Get(key + ".recipe");
        if (recipe == null || recipe.Outputs.Count == 0) return $"{label} · Recipe unavailable here.";
        var ingredients = recipe.Inputs.Select(i => $"{i.Count} × {Items.DisplayName(i.Item) ?? i.Item.ToString()}");
        return $"{label} × {recipe.Outputs[0].Count} · {string.Join(", ", ingredients)}";
    }
}
