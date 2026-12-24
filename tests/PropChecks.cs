// SPDX-License-Identifier: MIT
// The data beside src/Impacts/PropBreaking.cs: the blocks that run it, the feelers' templates and the program's slots.
using System.Text.Json;
using MoreSpells;

internal static class PropChecks
{
    private static readonly JsonSerializerOptions Options = new() { ReadCommentHandling = JsonCommentHandling.Skip };
    private static JsonElement Read(string path) => JsonSerializer.Deserialize<JsonElement>(File.ReadAllText(path), Options);
    private static void Check(bool ok, string message) { if (!ok) throw new InvalidDataException(message); }

    private static bool Breaks(JsonElement effects) => effects.ValueKind == JsonValueKind.Array && effects.EnumerateArray().Any(e =>
        e.TryGetProperty("damage", out var d) && (d.TryGetProperty("wood", out _) || d.TryGetProperty("stone", out _) || d.TryGetProperty("metal", out _)));

    /// <summary>An area with wood, stone or metal damage must run the code that takes it to things, and only such a one.</summary>
    public static void EveryAreaRunsTheCode()
    {
        var found = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var file in Directory.GetFiles("blocks", "*.json"))
        {
            if (!Read(file).TryGetProperty("spells", out var spells)) continue;
            foreach (var spell in spells.EnumerateObject())
            {
                if (!spell.Value.TryGetProperty("delivery", out var delivery) || !delivery.TryGetProperty("type", out var type)) continue;
                var text = spell.Value.GetRawText();
                var burst = type.GetString() == "projectile" && delivery.TryGetProperty("onImpact", out var impact) &&
                    impact.EnumerateArray().Any(e => e.TryGetProperty("area", out var a) && Breaks(a.GetProperty("effects")));
                var area = type.GetString() is "zone" or "around" or "cone" &&
                    (Breaks(delivery.GetProperty("effects")) || delivery.TryGetProperty("onStart", out var start) && Breaks(start));
                Check(text.Contains("more-spells.PropBurst") == burst, $"{spell.Name}: a burst that hurts things runs PropBurst, and nothing else does");
                Check(text.Contains("more-spells.PropArea") == area, $"{spell.Name}: an area that hurts things runs PropArea, and nothing else does");
                if (!area && !burst) continue;
                found.Add(spell.Name);
                // PropArea.Of reads the spell's own delivery, and a line as a wall
                Check(!spell.Value.TryGetProperty("eternal", out var eternal) || !eternal.TryGetProperty("delivery", out _), $"{spell.Name}: PropArea.Of doesn't know an Eternal's own shape or time");
                Check(!delivery.TryGetProperty("shape", out var shape) || shape.GetString() != "line" || delivery.TryGetProperty("across", out var across) && across.GetBoolean(),
                    $"{spell.Name}: PropArea.Of takes a line for a wall, which runs across");
            }
        }
        Check(found.SetEquals(PropBreaking.Spells), $"PropBreaking.Spells lists others than the blocks: {string.Join(", ", found.Except(PropBreaking.Spells).Concat(PropBreaking.Spells.Except(found)))}");
    }

    public static void TheFeelersAreAsTheCodeHasThem()
    {
        var templates = Read("content/core.json").GetProperty("templates").GetProperty("add").EnumerateArray()
            .Where(t => t.GetProperty("name").GetString()!.StartsWith("more-spells.feeler-", StringComparison.Ordinal)).ToArray();
        Check(templates.Select(t => int.Parse(t.GetProperty("name").GetString()!["more-spells.feeler-".Length..])).SequenceEqual(PropArea.Feelers), "a feeler for each size, and no other");
        var bodies = new HashSet<uint>();
        foreach (var t in templates)
        {
            var fields = t.GetProperty("fields");
            var name = t.GetProperty("name").GetString()!;
            Check(name.EndsWith("-" + fields.GetProperty("ColliderResourceComponent.colliders[0].dataArray[0].shape.radius").GetInt32()), $"{name}: its radius");
            Check(bodies.Add(fields.GetProperty("ColliderResourceComponent.colliders[0].joltObjects[0].hash").GetUInt32()), $"{name}: a body of its own");
            Check(fields.GetProperty("Impact.program").GetGuid() == PropBreaking.FeelProgram, $"{name}: its program");
        }
    }

    public static void TheProgramsAreAssembled()
    {
        const string At = "src/Impacts/programs/";
        foreach (var (name, guid) in new[] { ("prop_hits", PropBreaking.HitProgram), ("prop_feel", PropBreaking.FeelProgram) })
        {
            Check(File.ReadAllText(At + name + ".kimp").Contains($"\nprogram {guid}\n"), $"{name}.kimp: its GUID");
            Check(File.ReadAllBytes(At + name + ".bin").AsSpan().SequenceEqual(PropBreaking.Read(name + ".bin")), $"{name}.bin is what the mod carries");
        }
        var hits = File.ReadAllText(At + "prop_hits.kimp");
        Check(hits.Contains($"$Target{PropBreaking.Slots - 1}::value ") && !hits.Contains($"$Target{PropBreaking.Slots}::value"), "prop_hits.kimp has as many slots as the code fills");
    }
}
