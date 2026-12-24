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

    /// <summary>Meteor Swarm hits as in 0.3.0. That release asked Explosions.Explode for a Fireball of 3 m, which runs the explosion below with
    /// the values below (Kiln's ExplosionCore.CarrierConfigs) and leaves everything else to it: who counts as a foe, the kind of attack, no blocking.</summary>
    public static void TheSwarmsBlast()
    {
        var copy = Read("content/core.json").GetProperty("templates").GetProperty("add").EnumerateArray()
            .Single(t => t.GetProperty("name").GetString() == MoreSpells.GreaterEvocation.MeteorBlast);
        var game = Explosions.CarrierFor(ExplosionLook.Fireball, MoreSpells.GreaterEvocation.MeteorRadius)!.Value;
        Check(copy.GetProperty("base").GetString() == game.Template && game.HitRadius == 3.2f, $"a copy of {game}");
        var changed = copy.GetProperty("fields").EnumerateObject().ToList();
        Check(changed.All(f => f.Value.GetString() == "none") && changed.Select(f => f.Name).Order()
            .SequenceEqual(["OnDestroy.notifier", "OnDestroy.sfx", "VfxComponentResource.vfx"]), "only its picture and its sound are gone");
        foreach (var damage in new[] { MoreSpells.GreaterEvocation.MeteorDamage, MoreSpells.GreaterEvocation.EternalMeteorDamage })
        {
            var released = new ExplosionSpec { Damage = new DamageSetup { Fire = damage, Wood = 23, Stone = 7, Metal = 7 }, Debuff = MoreSpells.GreaterEvocation.Burning, DebuffDuration = TimeSpan.FromSeconds(4) };
            var now = MoreSpells.GreaterEvocation.BlastConfigs(damage);
            Check(now.Count == 6 && now["Damage1"].Equals(released.Damage) && now["NoiseRange"].Equals(released.NoiseRange)
                && now["DebuffType"].Equals(released.Debuff) && now["DebuffDuration"].Equals(released.DebuffDuration), $"the values of a {damage} blast");
            // sigdb/types, keen::impact: PushBackForce Small is 1, HitReactionType Medium (the default) is 3
            Check(released.Reaction == HitReaction.Medium && now["PushBackStrength"].Equals(1) && now["hitReactionType"].Equals(3), "push and stagger");
        }
        Check((MoreSpells.GreaterEvocation.MeteorDamage, MoreSpells.GreaterEvocation.EternalMeteorDamage) == (95f, 140f), "0.3.0's damage");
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
