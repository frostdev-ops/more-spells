using System.Text.Json;

internal static class SpellVisuals
{
    public static void AllSpellsHaveEffects()
    {
        var files = Directory.EnumerateFiles("blocks", "*.json").Select(Read).ToArray();
        var effects = files.SelectMany(f => Entries(f, "vfx")).ToDictionary(p => p.Name, p => p.Value);
        foreach (var (name, effect) in effects)
        {
            var particles = effect.GetProperty("particles");
            Check(particles.GetArrayLength() > 0, $"{name} is empty");
            foreach (var particle in particles.EnumerateArray())
            {
                var path = particle.GetProperty("texture").GetString();
                Check(path?.StartsWith("vfx/", StringComparison.Ordinal) == true && File.Exists(path),
                    $"{name} has a missing particle texture {path}");
                // alpha blending (the default) reads the texture's alpha: an RGB PNG draws as an opaque square
                var alphaBlend = !particle.TryGetProperty("blend", out var blend) || blend.GetString() == "alpha";
                Check(!alphaBlend || HasAlpha(path!), $"{name} alpha-blends {path}, which has no alpha channel: use additive");
            }
        }

        var spells = new HashSet<string>();
        foreach (var root in files)
        foreach (var section in root.EnumerateObject().Where(p => p.Name != "vfx"))
        foreach (var entry in Entries(root, section.Name))
        {
            var references = References(entry.Value).ToList();
            foreach (var id in references)
                Check(!string.IsNullOrEmpty(id) && (id.StartsWith("game:") || effects.ContainsKey(id)),
                    $"{entry.Name} uses unknown visual {id}");
            if (section.Name == "spells")
                Check(spells.Add(entry.Name) && references.Count > 0, $"{entry.Name} needs a cast, delivery or hit visual");
        }

        // The four native spell pairs each need a private cast. Both the sequence event and its item
        // fallback can give the caster Shroud Fatigue before anything lands.
        var core = Read("content/core.json");
        var items = core.GetProperty("items");
        var sequences = core.GetProperty("sequences").GetProperty("add").EnumerateArray()
            .ToDictionary(s => s.GetProperty("name").GetString(), s => s.GetProperty("fields"));
        var templates = core.GetProperty("templates").GetProperty("add").EnumerateArray()
            .Select(t => t.GetProperty("name").GetString()).ToHashSet();
        foreach (var item in items.GetProperty("add").EnumerateArray())
        {
            var name = item.GetProperty("name").GetString();
            var key = name.Replace("-eternal", "");
            spells.Add(key["more-spells.".Length..]);
            var data = items.GetProperty(name);
            var sequence = data.GetProperty("sequences[0].sequence").GetString();
            Check(sequence == key + ".cast" && sequences.ContainsKey(sequence), $"{name} lost its private cast");
            var fields = sequences[sequence];
            Check(fields.TryGetProperty("events[ApplyBuffEvent#0].buffTypeOverride", out var buff) &&
                buff.GetString() == "none", $"{name} inherited Shroud Fatigue from its cast");
            Check(data.TryGetProperty("equipment.appliedBuff", out var fallback) && fallback.GetString() == "none",
                $"{name} inherited Shroud Fatigue from its item");
            if (key == "more-spells.meteor")
                Check(item.GetProperty("base").GetString().Contains("_Meteor_"), $"{name} lost its meteor");
            else
            {
                Check(fields.GetProperty("events[SpawnEntityEvent#0].templateReference").GetString() == key + ".beam" &&
                    templates.Contains(key + ".beam"),
                    $"{name} lost its individually coloured beam");
            }
        }
        Check(spells.Remove("orbital-strike"), "The creative spell must include VFX");
        Check(spells.Count == 73, $"Checked only {spells.Count} distinct spells");
    }

    public static void SpellVolumes()
    {
        var files = Directory.EnumerateFiles("blocks", "*.json").Select(Read).ToArray();
        var spells = files.SelectMany(f => Entries(f, "spells")).ToDictionary(e => e.Name, e => e.Value.GetProperty("delivery"));
        var fx = files.SelectMany(f => Entries(f, "vfx")).ToDictionary(e => e.Name, e => e.Value.GetProperty("particles"));
        // a spell that wears the library's look (looks/on.json) is checked against its recipe by tools/looks-blocks.py instead
        var library = JsonSerializer.Deserialize<JsonElement>(File.ReadAllText("looks/on.json")).GetProperty("spells")
            .EnumerateArray().Select(s => s.GetString()).ToHashSet();
        foreach (var name in new[] { "burning-hands", "gust-of-wind", "prismatic-spray", "ice-storm", "void-hunger", "spike-growth" })
        {
            if (library.Contains(name)) continue;
            var spell = spells[name];
            var vfx = spell.GetProperty("vfx");
            var look = fx[(vfx.ValueKind == JsonValueKind.String ? vfx : vfx.GetProperty("name")).GetString()];
            var cone = spell.GetProperty("type").GetString() == "cone";
            var volume = look.EnumerateArray().Where(p => p.TryGetProperty("shader", out var shader)
                && shader.GetProperty("file").GetString() == "shaders/build/field.spv").ToArray();
            Check(volume.Length > 0, $"Missing volume for {name}");
            foreach (var part in volume)
            {
                var args = part.GetProperty("shader").GetProperty("constants");
                Check(args[1].GetDouble() == spell.GetProperty(cone ? "range" : "radius").GetDouble(), name);
                if (!cone) continue;
                Check(args[3].GetDouble() == spell.GetProperty("vfxAhead").GetDouble() &&
                    Math.Abs(360 * args[2].GetDouble() / Math.PI - spell.GetProperty("angle").GetDouble()) < .001, name);
            }
        }
        var door = fx["dimension-door-portal"].EnumerateArray().Where(p => p.TryGetProperty("shader", out _)).ToList();
        Check(door.Count == 3 && door.All(p => p.GetProperty("shader").GetProperty("constants")[0].GetInt32() == 5),
            "Dimension Door needs a world-facing opening and a passage with depth");
        Check(fx["hold-bonds"].EnumerateArray().All(p => p.GetProperty("lifetime").GetInt32() == 6
            && p.GetProperty("shader").GetProperty("file").GetString() == "shaders/build/aura.spv"), "Hold Person");
    }

    public static void AttachedEffects()
    {
        var effects = Directory.EnumerateFiles("blocks", "*.json").Select(Read)
            .SelectMany(f => Entries(f, "vfx")).ToDictionary(p => p.Name, p => p.Value.GetProperty("particles"));
        var wards = Entries(Read("blocks/wards.json"), "vfx").Select(p => p.Name).ToArray();
        Check(wards.Length == 9, "each ward needs an attached look");
        foreach (var name in wards.Append("spirit-halo").Append("blade-barrier-whirl"))
        {
            var particles = effects[name].EnumerateArray().ToArray();
            Check(particles.Length > 0 && particles.Sum(p => p.GetProperty("burst").GetInt32()) <= 160, name);
            foreach (var p in particles)
            {
                Check(!p.TryGetProperty("rate", out _) && p.GetProperty("size").GetDouble() < 1 &&
                    p.GetProperty("lifetime").GetDouble() >= (name == "blade-barrier-whirl" ? 15 : 12),
                    $"{name} must not stamp short-lived copies of the character");
                var shader = p.GetProperty("shader");
                Check(shader.GetProperty("file").GetString() == "shaders/build/aura.spv" &&
                    shader.GetProperty("constants").GetArrayLength() == 8, name);
            }
        }
        Check(BitConverter.ToUInt32(File.ReadAllBytes("shaders/build/aura.spv")) == 0x07230203, "Missing SPIR-V hook");
        // Exercise the actual authored paths instead of a separate orbit simulation.
        foreach (var (id, path, n, period) in new[] { ("spirit-halo", 2, 3, 7.08), ("blade-barrier-whirl", 3, 6, 3.0) })
        {
            var centers = effects[id].EnumerateArray().Select(p => p.GetProperty("shader").GetProperty("constants"))
                .Where(c => c[0].GetDouble() == path && c[5].GetDouble() == 0).Select(c => (c[4].GetDouble(), c[3].GetDouble()))
                .Distinct().Order().ToArray();
            Check(centers.Length == n, id);
            for (int i = 0; i < n; i++)
                Check(Math.Abs(centers[i].Item1 - Math.Tau * i / n) < 0.001 &&
                    Math.Abs(centers[i].Item2 * period - Math.Tau) < 0.001, $"Uneven orbit in {id}");
        }
    }

    private static IEnumerable<JsonProperty> Entries(JsonElement o, string key) =>
        o.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.Object ? value.EnumerateObject() : [];

    private static IEnumerable<string> References(JsonElement o)
    {
        if (o.ValueKind == JsonValueKind.Object)
        {
            foreach (var p in o.EnumerateObject())
                if (p.Name == "vfx")
                    yield return (p.Value.ValueKind == JsonValueKind.String ? p.Value : p.Value.GetProperty("name")).GetString();
                else
                    foreach (var id in References(p.Value)) yield return id;
        }
        else if (o.ValueKind == JsonValueKind.Array)
            foreach (var v in o.EnumerateArray())
                foreach (var id in References(v)) yield return id;
    }

    private static JsonElement Read(string path) => JsonSerializer.Deserialize<JsonElement>(
        File.ReadAllText(path), new JsonSerializerOptions { ReadCommentHandling = JsonCommentHandling.Skip });

    private static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidDataException(message);
    }

    // A PNG with an alpha channel (IHDR colour type 4 or 6) or a tRNS chunk before its image data.
    private static bool HasAlpha(string path)
    {
        var png = File.ReadAllBytes(path);
        if (png.Length < 26 || png[25] is 4 or 6) return png.Length >= 26;
        for (var at = 8; at + 8 <= png.Length;)
        {
            var length = System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(at));
            var type = System.Text.Encoding.ASCII.GetString(png, at + 4, 4);
            if (type == "tRNS") return true;
            if (type == "IDAT" || length < 0) return false;
            at += 12 + length;
        }
        return false;
    }
}
