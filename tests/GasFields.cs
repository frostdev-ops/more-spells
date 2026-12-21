using System.Globalization;
using System.Text.Json;
using Kiln;

// The gas clouds deal a flat part plus a share of the target's maximum health, capped lower for bosses. Kiln's own arithmetic
// (DamageBlock.MaxHealthShareFor, the same one a hit uses) works out what the blocks give a foe, and the texts must say the same.
internal static class GasFields
{
    private static readonly JsonSerializerOptions Options = new()
    {
        ReadCommentHandling = JsonCommentHandling.Skip,
        PropertyNameCaseInsensitive = true,
    };

    private static JsonElement Read(string path) => JsonSerializer.Deserialize<JsonElement>(File.ReadAllText(path), Options);

    private static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidDataException(message);
    }

    private static string Number(double n) => n.ToString("0.##", CultureInfo.InvariantCulture);

    public static void MaxHealthShares()
    {
        // name, file, flat per second, share, cap, boss cap
        foreach (var (name, file, flat, share, cap, bossCap) in new[] {
            ("stinking-cloud", "blocks/conjuration.json", 15f, 0.01f, 8f, 4f),
            ("cloudkill", "blocks/greater-conjuration.json", 18f, 0.015f, 12f, 5f) })
        {
            var spell = Read(file).GetProperty("spells").GetProperty(name);
            var zone = spell.GetProperty("delivery");
            Check(zone.GetProperty("tickEvery").GetDouble() == 1, $"{name}: the texts count damage a second");
            var json = zone.GetProperty("effects")[0].GetProperty("damage");
            var damage = json.Deserialize<DamageBlock>(Options)!;
            Check(damage.Flat && damage.Poison == flat && damage.Total == flat, $"{name}: flat part changed");
            Check(damage.MaxHealthShare?.Poison == share && damage.MaxHealthShare.Total == share, $"{name}: share changed");

            // A common foe takes the share; a big one hits the cap; a boss its own lower cap; an unknown rank the lowest.
            float Added(int maxHealth, CreatureRank? rank) => damage.MaxHealthShareFor(maxHealth, rank).Poison;
            Check(Math.Abs(Added(500, CreatureRank.Ordinary) - 500 * share) < 0.01f, $"{name}: share of a small foe");
            Check(Added(100_000, CreatureRank.Ordinary) == cap, $"{name}: ordinary cap");
            Check(Added(100_000, CreatureRank.Elite) == cap, $"{name}: an elite takes the ordinary cap");
            Check(Added(100_000, CreatureRank.Boss) == bossCap && bossCap < cap, $"{name}: boss cap");
            Check(Added(100_000, null) == bossCap, $"{name}: an unknown rank takes the smallest cap");
            Check(Added(0, CreatureRank.Ordinary) == 0, $"{name}: nothing for a target without health");

            // Each text says the flat number, the share and the cap.
            var said = $"{Number(flat)} poison damage a second plus {Number(share * 100)}% of their maximum health (at most {Number(cap)} more, less on bosses)";
            Check(spell.GetProperty("description").GetString()!.Contains(said), $"{name}: description does not say '{said}'");
            Check(spell.GetProperty("eternal").GetProperty("description").GetString()!.Contains(said),
                $"{name}: Eternal description does not say '{said}'");
            Check(!spell.GetProperty("eternal").TryGetProperty("delivery", out _), $"{name}: the Eternal must keep the same cloud");
        }
    }
}
