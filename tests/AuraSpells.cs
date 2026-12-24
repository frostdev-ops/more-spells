using System.Text.Json;

// 0.3.0's two reworked casts, read from the blocks as the game gets them: Sunburst's sunlight on the caster, and the Strikes on every hit
// for 12 s. Their [KilnTest]s read the compiled blocks in a lab; these hold the same numbers and texts offline.
internal static class AuraSpells
{
    private static readonly JsonSerializerOptions Options = new() { ReadCommentHandling = JsonCommentHandling.Skip };

    private static JsonElement Read(string path) => JsonSerializer.Deserialize<JsonElement>(File.ReadAllText(path), Options);

    private static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidDataException(message);
    }

    public static void Sunburst()
    {
        var blocks = Read("blocks/evocation.json");
        var statuses = blocks.GetProperty("statuses");
        var spell = blocks.GetProperty("spells").GetProperty("sunburst");
        var cast = spell.GetProperty("delivery");
        Check(cast.GetProperty("type").GetString() == "self", "Sunburst: on the caster");
        var opening = cast.GetProperty("effects")[0];
        Check(opening.GetProperty("applies").GetString() == "sunburst-aura", "Sunburst: the cast puts the sunlight on");
        var flash = opening.GetProperty("area");
        Check(flash.GetProperty("radius").GetDouble() == 8 &&
              flash.GetProperty("effects")[0].GetProperty("applies").GetString() == "sunburst-stun", "Sunburst: the flash stuns within 8 m, once");

        var aura = statuses.GetProperty("sunburst-aura");
        Check(aura.GetProperty("seconds").GetDouble() == 15 && aura.GetProperty("tickEvery").GetDouble() == 1 &&
              aura.GetProperty("refreshes").GetBoolean(), "Sunburst: 15 s, a pulse a second, a recast starts it over");
        var pulse = aura.GetProperty("onTick")[0].GetProperty("area");
        var burn = pulse.GetProperty("effects")[0];
        Check(pulse.GetProperty("radius").GetDouble() == 8 && pulse.GetProperty("affects").GetString() == "enemies", "Sunburst: enemies within 8 m");
        var fire = burn.GetProperty("damage");
        Check(fire.GetProperty("fire").GetDouble() == 35 && fire.GetProperty("flat").GetBoolean() && !burn.TryGetProperty("applies", out _),
            "Sunburst: 35 flat fire a second, and no stun after the flash");
        Check(burn.GetProperty("flinch").GetString() == "none", "Sunburst: the burns don't flinch (a flinch a second would hold every foe near)");

        var light = statuses.GetProperty("sunburst-healing-light-aura");
        var heal = light.GetProperty("onTick")[0].GetProperty("area");
        Check(light.GetProperty("seconds").GetDouble() == 15 && heal.GetProperty("radius").GetDouble() == 8 &&
              heal.GetProperty("effects")[0].GetProperty("then")[0].GetProperty("heal").GetInt32() == 3, "Healing Light: 3 a second per foe in the same 8 m, 15 s");

        var said = "for 15 seconds: every enemy within 8 metres burns for 35 fire damage a second";
        Check(spell.GetProperty("description").GetString()!.Contains(said) &&
              spell.GetProperty("eternal").GetProperty("description").GetString()!.Contains(said), $"Sunburst's texts must say '{said}'");
        Check(spell.GetProperty("cast").GetProperty("manaCost").GetInt32() <= spell.GetProperty("eternal").GetProperty("manaCost").GetInt32(),
            "Sunburst: the Eternal costs at least the charge");
    }

    public static void Strikes()
    {
        var blocks = Read("blocks/martial.json");
        var statuses = blocks.GetProperty("statuses");
        foreach (var name in new[] { "searing-strike-ready", "thunder-strike-ready", "searing-strike-spread-ready", "thunder-strike-arc-ready" })
        {
            var status = statuses.GetProperty(name);
            var hit = status.GetProperty("onHitDealt");
            Check(status.GetProperty("seconds").GetDouble() == 12, $"{name}: 12 s");
            Check(!hit.TryGetProperty("hits", out _) && !hit.TryGetProperty("consume", out _), $"{name}: every hit while it lasts, none used up");
            Check(!hit.TryGetProperty("countKilnHits", out _), $"{name}: its own hits never trigger it again");
            Check(hit.GetProperty("attacks").GetString() == "melee, ranged", $"{name}: melee and ranged hits only");
        }
        var spells = blocks.GetProperty("spells");
        foreach (var (name, adds) in new[] { ("searing-strike", "adds 10 fire damage"), ("thunder-strike", "adds 15 lightning damage") })
        {
            var spell = spells.GetProperty(name);
            Check(spell.GetProperty("cast").GetProperty("chargeSeconds").GetDouble() == 0.5, $"{name}: a 0.5 s cast");
            var said = $"For 12 seconds, every melee or ranged hit {adds}";
            Check(spell.GetProperty("description").GetString()!.StartsWith(said) &&
                  spell.GetProperty("eternal").GetProperty("description").GetString()!.StartsWith(said), $"{name}: texts must say '{said}'");
        }
        Check(statuses.GetProperty("searing-strike-ready").GetProperty("onHitDealt").GetProperty("effects")[0]
            .GetProperty("damage").GetProperty("fire").GetDouble() == 10, "Searing Strike: 10 fire a hit");
        Check(statuses.GetProperty("thunder-strike-ready").GetProperty("onHitDealt").GetProperty("effects")[0]
            .GetProperty("damage").GetProperty("lightning").GetDouble() == 15, "Thunder Strike: 15 lightning a hit");
    }
}
