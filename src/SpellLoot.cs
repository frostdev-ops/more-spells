// SPDX-License-Identifier: MIT
using Kiln;

namespace MoreSpells;

/// <summary>One optional stack in a newly generated treasure or caster inventory, shared by everyone who opens it.</summary>
internal sealed class SpellLoot
{
    private const string ModId = "more-spells";
    private readonly Scheduler _scheduler;
    private readonly Logger _log;

    private SpellLoot(Mod mod)
    {
        _scheduler = mod.Context.Scheduler;
        _log = mod.Context.Log;
    }

    internal static void Register(Mod mod)
    {
        var loot = new SpellLoot(mod);
        // Both subscriptions belong to this load. Kiln removes them and drops unprocessed posts on unload.
        if (Capabilities.Is("content.loot_roll"))
        {
            try { Content.OnRoll(loot.OnRoll); }
            catch (NotSupportedException ex) { loot._log.Warn($"Spell chest rolls unavailable: {ex.Message}"); }
        }
        try { Events.On<EntityDropsEvent>(loot.OnFixedDrops, EventPriority.Lowest); }
        catch (KilnUnavailableException ex) { loot._log.Warn($"Spell caster drops unavailable: {ex.Message}"); }
    }

    // Content.OnRoll fires on a game worker once per fresh random fill, including hosted worlds.
    // Leave vanilla slots and level rolls intact. Inspect the source only on the next server tick.
    private void OnRoll(ref LootRoll roll)
    {
        if (roll.Kind != LootRollKind.Container || roll.Source.IsNone) return;
        var source = roll.Source;
        var level = roll.BaseLevel + roll.LevelOffset;
        _scheduler.Post(() => TryAward(source, level, fixedDrop: false));
    }

    // Some corpses have only a default inventory. A body with a random fill always belongs to OnRoll,
    // even when opened fast enough for both events to arrive on adjacent ticks.
    private void OnFixedDrops(EntityDropsEvent e)
    {
        if (e.Canceled || e.Container.IsNone || !World.Available ||
            World.Has(e.Container, "RandomLootContainer") || !e.Filled) return;
        TryAward(e.Container, e.LootLevel, fixedDrop: true);
    }

    private static readonly int[] TierStarts = [1, 12, 15, 21, 28, 37, 46];

    internal static int Tier(float level)
    {
        if (!float.IsFinite(level)) return 0;
        for (int i = TierStarts.Length; i > 0; i--)
            if (level >= TierStarts[i - 1]) return i;
        return 0;
    }

    internal static string Levels(int tier) => tier == TierStarts.Length
        ? $"{TierStarts[^1]}+" : $"{TierStarts[tier - 1]}–{TierStarts[tier] - 1}";

    internal static string? Select(string? template, float level, bool fixedDrop, int percentile)
    {
        int tier = Tier(level);
        if (tier == 0 || template == null || percentile is < 0 or >= 100) return null;
        int chance = template switch
        {
            "LootContainer_Enemy_Skeleton_Mage" or "LootContainer_Enemy_Skeleton_Mage_Dungeon"
                or "LootContainer_Enemy_Fogger_Banshee" or "LootContainer_Enemy_Fogger_HeavyMage"
                or "LootContainer_Enemy_Corpse_Drak_Mage_01" => 25,
            "LootContainer_Enemy_Skeleton_Elite_Necromancer" or "LootContainer_Enemy_Skeleton_Elite_Necromancer_Dungeon"
                or "LootContainer_Enemy_Fogger_Banshee_Elite" => 50,
            _ => 0
        };
        if (chance > 0) return percentile < chance ? $"caster-t{tier}" : null;

        const string prefix = "LootChest_Random_";
        if (fixedDrop || !template.StartsWith(prefix, StringComparison.Ordinal)
            || template.Contains("test", StringComparison.OrdinalIgnoreCase)
            || template.Contains("_trigger", StringComparison.OrdinalIgnoreCase)) return null;
        if (template.StartsWith("LootChest_Random_HollowHall_Sarcophagus_", StringComparison.Ordinal)
            && template.Contains("_Mage_T", StringComparison.Ordinal)) return $"treasure-t{tier}";
        // Match a whole material token, including the locked, water, Shroud and sarcophagus variants.
        var material = template.AsSpan(prefix.Length);
        var end = material.IndexOf('_');
        if (end >= 0) material = material[..end];
        chance = material.Equals("wood", StringComparison.OrdinalIgnoreCase) ? 10
            : material.Equals("silver", StringComparison.OrdinalIgnoreCase) ? 25
            : material.Equals("gold", StringComparison.OrdinalIgnoreCase) ? 40 : 0;
        return percentile < chance ? $"treasure-t{tier}" : null;
    }

    private void TryAward(EntityId source, float level, bool fixedDrop)
    {
        if (!Spawn.Available || !Items.Available) return;
        var template = Spawn.Inspect(source)?.TemplateName;
        if (Select(template, level, fixedDrop, Random.Shared.Next(100)) is not { } name) return;
        if (Blocks.Find(name, ModId) is LootTableHandle table) _ = GiveAsync(table, source);
    }

    private async Task GiveAsync(LootTableHandle table, EntityId source)
    {
        try
        {
            // Never evict a vanilla reward or hand an overflow stack to the player who opened the chest.
            var results = await table.Give(source, options: GiveOptions.AllOrNothing);
            foreach (var result in results)
                if (!result.Ok && result.Status is not (ItemsStatus.NoRoom or ItemsStatus.NoInventory))
                    _log.Warn($"Spell loot {table.Name} for {source}: {result.Reason}");
        }
        catch (Exception ex)
        {
            _log.Warn($"Spell loot {table.Name} for {source}: {ex.Message}");
        }
    }
}
