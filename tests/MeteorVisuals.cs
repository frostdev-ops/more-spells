// SPDX-License-Identifier: MIT
using System.Text.Json;
using Kiln;

internal static class MeteorVisuals
{
    private static JsonElement Read(string path) => JsonSerializer.Deserialize<JsonElement>(
        File.ReadAllText(path), new JsonSerializerOptions { ReadCommentHandling = JsonCommentHandling.Skip });

    private static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidDataException(message);
    }

    public static void NativeMeteor()
    {
        var core = Read("content/core.json");
        var clone = core.GetProperty("templates").GetProperty("add").EnumerateArray()
            .Single(t => t.GetProperty("name").GetString() == "more-spells.meteor.impact");
        Check(clone.GetProperty("base").GetString() == "Explosion_Player_Spell_Meteor_Explosion", "Meteor's native explosion");
        var fields = clone.GetProperty("fields");
        // Keep collision, damage, sound, post-hit timing and terrain inherited.
        Check(fields.EnumerateObject().Count() == 3 && fields.GetProperty("OnDestroy.cameraShake.trauma").GetDouble() is > 0 and <= 0.08,
            "Only the visuals and per-meteor camera impulse should change");
        var id = clone.GetProperty("guid").GetGuid();
        var items = core.GetProperty("items").GetProperty("add").EnumerateArray().Where(i =>
            i.GetProperty("name").GetString() is "more-spells.meteor" or "more-spells.meteor-eternal").ToList();
        Check(items.Count == 2 && items.All(i => i.GetProperty("refs").GetProperty("equipment.placedEntity").GetGuid() == id),
            "Both Meteor spells use their own explosion");
        var looks = Read("blocks/meteor.json").GetProperty("vfx");
        var cast = core.GetProperty("sequences").GetProperty("add").EnumerateArray()
            .Single(s => s.GetProperty("name").GetString() == "more-spells.meteor.cast").GetProperty("fields");
        Check(cast.GetProperty("events[VfxNotifierEvent#0].vfx").GetGuid() == BlockIds.Derive("more-spells", "vfx", "meteor-kindling")
            && !cast.GetProperty("events[VfxNotifierEvent#0].hasVfxParameters").GetBoolean() && looks.TryGetProperty("meteor-kindling", out _),
            "The staff lights up on release, without an inherited game parameter block");
        Check(cast.GetProperty("events[CameraShakeEvent#0].trauma").GetDouble() <= 0.08, "Volley shake");
        foreach (var (field, look) in new[] { ("VfxComponentResource.vfx", "meteor-descent"), ("OnDestroy.vfx", "meteor-aftermath") })
        {
            Check(fields.GetProperty(field).GetGuid() == BlockIds.Derive("more-spells", "vfx", look), look);
            var vfx = looks.GetProperty(look);
            Check(vfx.GetProperty("light").GetProperty("brightness").GetDouble() > 0, look);
            var layers = vfx.GetProperty("particles").EnumerateArray().ToList();
            Check(layers.Sum(p => p.GetProperty("maxCount").GetInt32()) <= 160, $"{look} budget per stone");
            foreach (var layer in layers)
            {
                var shader = layer.GetProperty("shader");
                var file = shader.GetProperty("file").GetString();
                // the library's layers, its mesh stones among them, are checked with the library (tests/kit_motion.py)
                if (file == "shaders/build/kit.spv") continue;
                Check(file == "shaders/build/meteor.spv" && !layer.TryGetProperty("mesh", out _), look);
                var args = shader.GetProperty("constants");
                // the mode's fraction carries motion flags (meteor.hlsl floors it)
                if ((int)args[0].GetDouble() is 0 or 1)
                    Check(args[2].GetDouble() == 24 && args[3].GetDouble() == 0.5, "All flight layers share the native wait");
            }
        }
        Check(looks.GetProperty("meteor-descent").GetProperty("particles").EnumerateArray()
            .Any(p => p.TryGetProperty("delay", out var delay) && delay.GetDouble() == 0.5), "Contact on the native hit");
        Check(BitConverter.ToUInt32(File.ReadAllBytes("shaders/build/meteor.spv")) == 0x07230203, "Meteor shader missing");
    }
}
