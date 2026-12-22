// SPDX-License-Identifier: MIT
using System.Text.Json;

internal static class MissileVisuals
{
    public static void RapidFireAndGroundEffects()
    {
        var files = new[] { "greater-evocation", "guardians", "impacts", "looks" }
            .Select(name => JsonSerializer.Deserialize<JsonElement>(File.ReadAllText($"blocks/{name}.json"),
                new JsonSerializerOptions { ReadCommentHandling = JsonCommentHandling.Skip })).ToArray();
        var effects = files.SelectMany(f => f.GetProperty("vfx").EnumerateObject())
            .ToDictionary(e => e.Name, e => e.Value);
        var rapid = JsonSerializer.Deserialize<JsonElement>(File.ReadAllText("content/rapid-fire.json"));
        // Magic Missile and its four elemental darts (0.3.0) each copy Bonestorm's held channel: every release of each must be quiet.
        string[] channels = ["magic-missile", "fire-darts", "frost-darts", "shocking-darts", "venom-darts"];
        var releases = rapid.GetProperty("sequences").EnumerateObject().ToDictionary(r => r.Name, r => r.Value);
        if (!releases.Keys.ToHashSet().SetEquals(channels.Select(c => $"more-spells.{c}.cast")) ||
            releases.Values.Any(r => r.GetProperty("events[CameraShakeEvent#*].trauma").GetDouble() != 0))
            throw new InvalidDataException("Every release in each copied Bonestorm loop must be quiet, and only the mod's own five channels.");
        var impacts = rapid.GetProperty("templates");
        string[] volleys = [.. channels, "eldritch-blast", "scorching-ray"];
        foreach (var key in volleys)
            if (impacts.GetProperty($"more-spells.{key}.impact").GetProperty("OnDestroy.cameraShake.trauma").GetDouble() != 0)
                throw new InvalidDataException($"Each {key} projectile adds a camera jolt.");
        if (impacts.EnumerateObject().Count() != volleys.Length)
            throw new InvalidDataException("Limit the change to the mod's own seven projectiles.");

        var spells = files[0].GetProperty("spells");
        var missile = spells.GetProperty("magic-missile").GetProperty("delivery");
        foreach (var (key, kind, power) in new[] { ("magic-missile", "shroud", 11), ("fire-darts", "fire", 12), ("frost-darts", "ice", 12),
            ("shocking-darts", "lightning", 14), ("venom-darts", "poison", 9) })
        {
            var spell = spells.GetProperty(key);
            var shot = spell.GetProperty("delivery");
            var hit = shot.GetProperty("onHit").EnumerateArray().Single();
            if (hit.TryGetProperty("vfx", out _) || hit.GetProperty("damage").GetProperty(kind).GetInt32() != power ||
                shot.TryGetProperty("pierce", out var pierce) && pierce.GetInt32() != 0 ||
                !shot.TryGetProperty("homing", out _) || spell.GetProperty("eternal").TryGetProperty("delivery", out _))
                throw new InvalidDataException($"{key}: both tiers should home and stop on one enemy without an extra hit flash.");
            // the darts fly exactly as Magic Missile does: the same speed, reach, spread and homing; only the hit and the look differ
            foreach (var part in new[] { "speed", "range", "count", "spread", "homing" })
                if (shot.GetProperty(part).GetRawText() != missile.GetProperty(part).GetRawText())
                    throw new InvalidDataException($"{key}: its {part} differs from Magic Missile's.");
            if (key != "magic-missile" && !hit.TryGetProperty("applies", out _))
                throw new InvalidDataException($"{key}: each dart carries its element's status.");

            // Only an explicit onImpact visual suppresses the projectile look's built-in burst.
            var contact = shot.GetProperty("onImpact").EnumerateArray().Single();
            if (contact.EnumerateObject().Single().Name != "vfx")
                throw new InvalidDataException($"{key}: contact must be visual only.");
            foreach (var stage in new[] { shot, contact })
            {
                var vfx = stage.GetProperty("vfx");
                var name = vfx.ValueKind == JsonValueKind.String ? vfx.GetString()! : vfx.GetProperty("name").GetString()!;
                // a dart that wears the library's look (looks/on.json) wears its pieces, lights and all; the rest keep the quiet ones
                if (name.StartsWith("kit-", StringComparison.Ordinal)) continue;
                if (!effects.TryGetValue(name, out var look) || look.TryGetProperty("light", out _))
                    throw new InvalidDataException($"{key}: use local particles without camera effects or repeated point flashes.");
            }
        }

        foreach (var (name, look) in effects)
        foreach (var p in look.GetProperty("particles").EnumerateArray())
            if (p.TryGetProperty("mesh", out var mesh) && mesh.GetString() == "quad-xz" ||
                p.GetProperty("texture").GetString() is "vfx/shockwave-ring.png" or "vfx/impact-orbit.png" or
                    "vfx/spirit-nimbus.png" or "vfx/hold-seal.png")
                throw new InvalidDataException($"{name} still contains a suspended floor graphic.");
    }
}
