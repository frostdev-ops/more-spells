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
        var releases = rapid.GetProperty("sequences").EnumerateObject().Single();
        if (releases.Name != "more-spells.magic-missile.cast" ||
            releases.Value.GetProperty("events[CameraShakeEvent#*].trauma").GetDouble() != 0)
            throw new InvalidDataException("Every release in the copied Bonestorm loop must be quiet.");
        var impacts = rapid.GetProperty("templates");
        foreach (var key in new[] { "magic-missile", "eldritch-blast", "scorching-ray" })
            if (impacts.GetProperty($"more-spells.{key}.impact").GetProperty("OnDestroy.cameraShake.trauma").GetDouble() != 0)
                throw new InvalidDataException($"Each {key} projectile adds a camera jolt.");
        if (impacts.EnumerateObject().Count() != 3)
            throw new InvalidDataException("Limit the change to the mod's own three volleys.");
        var spell = files[0].GetProperty("spells").GetProperty("magic-missile");
        var shot = spell.GetProperty("delivery");
        var hit = shot.GetProperty("onHit").EnumerateArray().Single();
        if (hit.TryGetProperty("vfx", out _) || hit.GetProperty("damage").GetProperty("shroud").GetInt32() != 10 ||
            shot.TryGetProperty("pierce", out var pierce) && pierce.GetInt32() != 0 ||
            !shot.TryGetProperty("homing", out _) || spell.GetProperty("eternal").TryGetProperty("delivery", out _))
            throw new InvalidDataException("Both missile tiers should home and stop on one enemy without an extra hit flash.");

        // Only an explicit onImpact visual suppresses the projectile look's built-in burst.
        var contact = shot.GetProperty("onImpact").EnumerateArray().Single();
        if (contact.EnumerateObject().Single().Name != "vfx")
            throw new InvalidDataException("Missile contact must be visual only.");
        foreach (var stage in new[] { shot, contact })
        {
            var name = stage.GetProperty("vfx").GetString();
            if (!effects.TryGetValue(name, out var look) || look.TryGetProperty("light", out _))
                throw new InvalidDataException("Use local particles without camera effects or repeated point flashes.");
        }

        foreach (var (name, look) in effects)
        foreach (var p in look.GetProperty("particles").EnumerateArray())
            if (p.TryGetProperty("mesh", out var mesh) && mesh.GetString() == "quad-xz" ||
                p.GetProperty("texture").GetString() is "vfx/shockwave-ring.png" or "vfx/impact-orbit.png" or
                    "vfx/spirit-nimbus.png" or "vfx/hold-seal.png")
                throw new InvalidDataException($"{name} still contains a suspended floor graphic.");
    }
}
