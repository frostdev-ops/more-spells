// SPDX-License-Identifier: MIT
using System.Text.Json;

internal static class GroundZoneChecks
{
    public static void Targeting()
    {
        // All stationary circular zones should use their own radius for the cursor.
        // The two cache distances already serve Flaming Sphere and Moonbeam.
        var files = Directory.EnumerateFiles("blocks", "*.json").Select(path =>
            JsonSerializer.Deserialize<JsonElement>(File.ReadAllText(path),
                new JsonSerializerOptions { ReadCommentHandling = JsonCommentHandling.Skip })).ToArray();
        var spells = files.Where(f => f.TryGetProperty("spells", out _))
            .SelectMany(f => f.GetProperty("spells").EnumerateObject()).ToDictionary(p => p.Name, p => p.Value);
        foreach (var (name, spell) in spells)
        {
            var zone = spell.GetProperty("delivery");
            if (zone.GetProperty("type").GetString() != "zone") continue;
            if (name is "blade-barrier" or "cloudkill" or "wall-of-fire") continue;
            var cast = spell.GetProperty("cast");
            if (cast.GetProperty("aim").GetString() != "ground" ||
                zone.GetProperty("at").GetString() != "aim" || zone.TryGetProperty("ahead", out _) ||
                zone.GetProperty("onFail").GetArrayLength() != 0 ||
                zone.GetProperty("aimRange").GetInt32() is not (30 or 40) ||
                cast.TryGetProperty("aimRadius", out var size) && size.GetDouble() != zone.GetProperty("radius").GetDouble() ||
                cast.TryGetProperty("aimRange", out var range) && range.GetDouble() != zone.GetProperty("aimRange").GetDouble())
                throw new InvalidDataException($"{name} must place its zone at the ground cursor and skip a missing aim");
        }

        // Wall of Fire (0.3.0): a wall across the aim point, level, on the ground; the cursor's ring spans its length.
        var wall = spells["wall-of-fire"];
        var line = wall.GetProperty("delivery");
        var aim = wall.GetProperty("cast");
        if (aim.GetProperty("aim").GetString() != "ground" || line.GetProperty("at").GetString() != "aim" ||
            !line.GetProperty("groundAim").GetBoolean() || line.TryGetProperty("ahead", out _) ||
            line.GetProperty("onFail").GetArrayLength() != 0 || line.GetProperty("shape").GetString() != "line" ||
            !line.GetProperty("across").GetBoolean() || line.GetProperty("facing").GetString() != "level" ||
            !line.GetProperty("followsGround").GetBoolean() || line.GetProperty("maxGroundOffset").GetDouble() is < 0.5 or > 32 ||
            aim.GetProperty("aimRadius").GetDouble() != line.GetProperty("length").GetDouble() / 2 ||
            line.GetProperty("length").GetDouble() / line.GetProperty("vfxSpacing").GetDouble() > 16)
            throw new InvalidDataException("Wall of Fire must stand across the ground cursor, level and on the ground");

        var grove = spells["healing-grove"];
        var twin = grove.GetProperty("eternal");
        var balm = twin.GetProperty("onHit")[0];
        if (grove.GetProperty("delivery").GetProperty("affects").GetString() != "friends" ||
            twin.GetProperty("onCast")[0].GetProperty("run").GetString() != "more-spells.GroveCast" ||
            balm.GetProperty("run").GetString() != "more-spells.ZoneSignature" ||
            balm.GetProperty("cleanses")[0].GetString() != "bleed" ||
            files.Any(f => f.TryGetProperty("abilities", out var a) && a.TryGetProperty("healing-grove-balm-cast", out _)))
            throw new InvalidDataException("Balm must cleanse on the original grove's ticks, with one aim read.");
    }
}
