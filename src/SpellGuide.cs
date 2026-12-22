// SPDX-License-Identifier: MIT
using System;
using System.Collections.Generic;
using System.Globalization;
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

    // One private prompt when looting charges, in the player's language. Skip crafting, refunds and players who already know the command.
    private void OnReceived(ItemsReceivedEvent e)
    {
        if (e.Kind != ReceivedKind.Inventory || _introduced.Contains(e.Player) || !Chat.Available || !Items.Available) return;
        var key = Items.Get(e.Item)?.Name;
        // Only charge items have an Eternal recipe. Goodberries, for example, are food.
        if (key == null || !key.StartsWith("more-spells.", StringComparison.Ordinal)
            || !Content.Ready || !Content.Available || Content.Recipes.Get(key + "-eternal.recipe") == null) return;
        var game = Texts.GameLanguageOf(e.Player);
        var language = Texts.LanguageFor(game);
        var name = SpellName(key, e.Item, game, language) ?? e.DisplayName;
        if (Chat.Tell(e.Player, Texts.Get(language, "guide/found", name, $"{Commands.Prefix}spells {name}")))
            _introduced.Add(e.Player);
    }

    private void Show(CommandContext c)
    {
        var game = c.Source.IsPlayer ? Texts.GameLanguageOf(c.Source.Player) : null;
        var language = Texts.LanguageFor(game);
        string T(string key, params object?[] args) => Texts.Get(language, key, args);
        if (c.Source.IsPlayer) _introduced.Add(c.Source.Player);
        var command = Commands.Prefix + "spells";
        var example = T("guide/example");
        var query = string.Join(' ', c.Args).Trim();
        if (query.Length == 0)
        {
            c.Reply(T("guide/where"));
            c.Reply(T("guide/craft"));
            c.Reply(T("guide/try", command, example));
            return;
        }
        if (!Content.Ready || !Items.Available)
        {
            c.Reply(T("guide/loading"));
            return;
        }
        var search = Normalize(query);
        if (search.Length == 0)
        {
            c.Reply(T("guide/try-short", command, example));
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
                var info = Items.Lookup(key);
                var english = info?.DisplayName ?? spell;
                var name = info == null ? english : SpellName(key, info.Id, game, language) ?? english;
                // the block name, the English name or the name in the player's language
                if (search != $"t{tier}" && !spell.Contains(search, StringComparison.Ordinal)
                    && !Normalize(english).Contains(search, StringComparison.Ordinal) && !Normalize(name).Contains(search, StringComparison.Ordinal))
                    continue;
                matches.Add((tier, key, name));
            }
        }
        if (matches.Count == 0)
        {
            c.Reply(T("guide/none", command));
            return;
        }
        var match = matches.FirstOrDefault(s => Normalize(s.Name) == search || Normalize(s.Key["more-spells.".Length..]) == search);
        if (matches.Count == 1) match = matches[0];
        if (match.Key == null)
        {
            foreach (var group in matches.GroupBy(s => s.Tier))
                c.Reply(T("guide/tier", group.Key, SpellLoot.Levels(group.Key), string.Join(", ", group.Select(s => s.Name).Order())));
            return;
        }
        var caster = Blocks.Find($"caster-t{match.Tier}", "more-spells") as LootTableHandle;
        var sources = caster?.Block.Entries.Any(e => e.Item.Value == match.Key) == true ? " " + T("guide/casters") : "";
        c.Reply(T("guide/spell", match.Name, match.Tier, SpellLoot.Levels(match.Tier)) + sources);
        c.Reply(T("guide/alchemist") + " · " + Recipe(match.Key, T("guide/charges"), game, language));
        c.Reply(Recipe(match.Key + "-eternal", T("guide/eternal"), game, language));
    }

    /// <summary>A spell item's name in the player's language: the game's text for it (Kiln reads the blocks' and content's "texts"), else
    /// the mod's own table (a new item's name in another language is null until the world runs, Kiln 33.23); null for English.</summary>
    private static string? SpellName(string key, ItemId item, string? game, string language)
    {
        if (language == Texts.En) return null;
        try
        {
            if (Items.DisplayNameIn(item, game) is { Length: > 0 } shown) return shown;
        }
        catch (Exception)
        {
            // the table below
        }
        var spell = key["more-spells.".Length..];
        var eternal = spell.EndsWith("-eternal", StringComparison.Ordinal);
        var block = eternal ? spell[..^"-eternal".Length] : spell;
        return Texts.Translation(language, $"spells/{block}{(eternal ? "/eternal" : "")}/name")
            ?? Texts.Translation(language, $"content/{key}/name");
    }

    /// <summary>A name or search as the guide compares them: lower case, without accents, apostrophes and hyphens, and without the word
    /// that makes it the Eternal (English "Eternal ...", German "Ewiger ...", French "... éternel").</summary>
    internal static string Normalize(string text)
    {
        var plain = text.ToLowerInvariant().Where(ch => CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark)
            .Select(ch => Array.Find(Accented, a => a.Letters.Contains(ch)).Plain ?? ch.ToString());
        var name = string.Concat(plain).Replace("’", "").Replace("'", "").Replace('-', ' ').Trim();
        foreach (var prefix in Prefixes)
            if (name.StartsWith(prefix, StringComparison.Ordinal)) return name[prefix.Length..].Trim();
        foreach (var suffix in Suffixes)
            if (name.EndsWith(suffix, StringComparison.Ordinal)) return name[..^suffix.Length].Trim();
        return name;
    }

    // by hand: Kiln runs mods without the languages' data (invariant globalization), where string.Normalize takes no letter apart
    private static readonly (string Letters, string Plain)[] Accented =
    [
        ("àáâãäå", "a"), ("ç", "c"), ("èéêë", "e"), ("ìíîï", "i"), ("ñ", "n"), ("òóôõö", "o"), ("ùúûü", "u"), ("ýÿ", "y"),
        ("œ", "oe"), ("æ", "ae"), ("ß", "ss"),
    ];
    private static readonly string[] Prefixes = ["eternal ", "ewiger ", "ewige ", "ewiges "];
    private static readonly string[] Suffixes = [" eternelles", " eternels", " eternelle", " eternel"];

    private static string Recipe(string key, string label, string? game, string language)
    {
        if (!Content.Available) return $"{label} · {Texts.Get(language, "guide/no-data")}";
        var recipe = Content.Recipes.Get(key + ".recipe");
        if (recipe == null || recipe.Outputs.Count == 0) return $"{label} · {Texts.Get(language, "guide/no-recipe")}";
        var ingredients = recipe.Inputs.Select(i => $"{i.Count} × {IngredientName(i.Item, game, language)}");
        return $"{label} × {recipe.Outputs[0].Count} · {string.Join(", ", ingredients)}";
    }

    // The game's name for a material in the player's language where Kiln has it (a game client hosting the world); English otherwise
    // (a dedicated server reads no game texts of other languages).
    private static string IngredientName(ItemId item, string? game, string language)
    {
        string? name = null;
        try { if (language != Texts.En) name = Items.DisplayNameIn(item, game); }
        catch (Exception) { name = null; }
        return name is { Length: > 0 } ? name : Items.DisplayName(item) ?? item.ToString();
    }
}
