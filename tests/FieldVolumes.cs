// SPDX-License-Identifier: MIT
using System.Text.Json;

internal static class FieldVolumes
{
    public static void GroundedFields()
    {
        const string hook = "shaders/build/weather.spv";
        if (BitConverter.ToUInt32(File.ReadAllBytes(hook)) != 0x07230203)
            throw new InvalidDataException("Missing field motion shader");

        var fields = JsonSerializer.Deserialize<JsonElement>(File.ReadAllText("blocks/field-looks.json"),
            new JsonSerializerOptions { ReadCommentHandling = JsonCommentHandling.Skip }).GetProperty("vfx");
        foreach (var field in fields.EnumerateObject())
        foreach (var p in field.Value.GetProperty("particles").EnumerateArray())
        {
            if (p.TryGetProperty("mesh", out var mesh) && mesh.GetString() == "quad-xz" ||
                p.TryGetProperty("shape", out var shape) && shape.TryGetProperty("ring", out _) ||
                p.TryGetProperty("shader", out var s) && s.GetProperty("file").GetString() == "shaders/build/aura.spv" &&
                s.GetProperty("constants")[0].GetInt32() == 0)
                throw new InvalidDataException($"{field.Name} reintroduced a suspended floor or perimeter");
        }

        foreach (var (name, radius, seconds, path) in new[]
        {
            ("field-hail", 5, 4, 1), ("field-web", 4, 12, 2), ("field-void", 4.5, 10, 0),
            ("field-dial", 5, 3, 3), ("field-briars", 5, 14, 5), ("field-quake", 15, 10, 4),
            ("field-sporeshroud", 7, 12, 0)
        })
        {
            var field = fields.GetProperty(name);
            var particles = field.GetProperty("particles").EnumerateArray().ToArray();
            var layers = particles
                .Where(p => p.TryGetProperty("shader", out var s) && s.GetProperty("file").GetString() == hook)
                .Select(p => p.GetProperty("shader").GetProperty("constants")).ToArray();
            if (!layers.Any(c => c[0].GetInt32() == path) ||
                layers.Any(c => c.GetArrayLength() != 8 || c[1].GetDouble() != radius) ||
                particles.Sum(p => p.GetProperty("maxCount").GetInt32()) > 320)
                throw new InvalidDataException($"Check motion, radius and particle budget for {name}");

            double End(JsonElement particle)
            {
                var life = particle.GetProperty("lifetime");
                return (life.ValueKind == JsonValueKind.Array ? life[1] : life).GetDouble() +
                    (particle.TryGetProperty("duration", out var d) ? d.GetDouble() : 0);
            }

            if (Math.Abs(particles.Max(End) - seconds) > .001 ||
                field.GetProperty("light").GetProperty("lifetime").GetDouble() > seconds)
                throw new InvalidDataException($"Check that {name} lasts for the duration of its spell");

            if (name == "field-hail" &&
                (!layers.Any(c => c[0].GetInt32() == 0 && c[2].GetDouble() >= 8) ||
                 !layers.Any(c => c[0].GetInt32() == 1 && c[2].GetDouble() >= 8 && c[4].GetDouble() > 0) ||
                 !layers.Any(c => c[0].GetInt32() == 0 && c[2].GetDouble() < 1)))
                throw new InvalidDataException("Ice Storm needs its cloud, ricocheting hail and low crosswind");
        }
    }
}
