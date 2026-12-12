// SPDX-License-Identifier: MIT
using System.Text.Json;

internal static class GroveVisuals
{
    private static JsonElement Read(string name) => JsonSerializer.Deserialize<JsonElement>(
        File.ReadAllText($"blocks/{name}.json"), new JsonSerializerOptions { ReadCommentHandling = JsonCommentHandling.Skip });

    public static void RestorationVolumes()
    {
        var effects = Read("restoration").GetProperty("vfx");
        var grove = effects.GetProperty("mending-grove");
        var zone = Read("healing").GetProperty("spells").GetProperty("healing-grove").GetProperty("delivery");
        var seconds = zone.GetProperty("seconds").GetDouble();
        var radius = zone.GetProperty("radius").GetDouble();
        var light = grove.GetProperty("light");
        if (light.GetProperty("lifetime").GetDouble() != seconds || light.GetProperty("radius").GetDouble() < radius ||
            zone.GetProperty("vfx").GetProperty("name").GetString() != "mending-grove")
            throw new InvalidDataException("Grove light must cover the zone for its whole lifetime.");

        // The three plant layers share a curve. An unequal wind, branch count or
        // opening time would disconnect the leaves and flowers from the stems.
        var layers = new Dictionary<int, double[]>();
        foreach (var p in grove.GetProperty("particles").EnumerateArray())
        {
            var args = Constants(p);
            var mode = (int)args[0];
            if (args[1] != radius || p.GetProperty("lifetime").GetDouble() > seconds ||
                (mode < 4 && p.GetProperty("lifetime").GetDouble() != seconds))
                throw new InvalidDataException("Grove geometry and healing zone disagree.");
            if (mode < 3)
                layers.Add(mode, args[1..]);
        }
        if (layers.Count != 3 || !layers[0].SequenceEqual(layers[1]) || !layers[0].SequenceEqual(layers[2]))
            throw new InvalidDataException("Grove leaves or blossoms are detached from their stems.");

        var sprays = effects.GetProperty("mending-wave").GetProperty("particles").EnumerateArray().Select(Constants).ToArray();
        foreach (var book in new[] { "healing", "abjuration" })
        foreach (var spell in Read(book).GetProperty("spells").EnumerateObject())
        {
            var delivery = spell.Value.GetProperty("delivery");
            if (!delivery.TryGetProperty("vfx", out var vfx) || vfx.ValueKind != JsonValueKind.Object ||
                vfx.GetProperty("name").GetString() != "mending-wave") continue;
            var size = vfx.GetProperty("size").GetDouble();
            if (sprays.Any(a => Math.Abs(a[1] * size - delivery.GetProperty("radius").GetDouble()) > 0.001))
                throw new InvalidDataException($"The healing light falls short or overshoots for {spell.Name}.");
        }
    }

    private static double[] Constants(JsonElement p)
    {
        var shader = p.GetProperty("shader");
        var args = shader.GetProperty("constants").EnumerateArray().Select(n => n.GetDouble()).ToArray();
        if (shader.GetProperty("file").GetString() != "shaders/build/grove.spv" || args.Length != 8 ||
            p.TryGetProperty("mesh", out var mesh) && mesh.GetString() == "quad-xz")
            throw new InvalidDataException("Restoration needs a volume, with no flat marker.");
        return args;
    }
}
