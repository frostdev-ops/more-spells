// SPDX-License-Identifier: MIT
using System.Text.Json;
using Kiln;
using Kiln.Testing;
using Assert = Kiln.Testing.Assert;

namespace MoreSpells;

public sealed class GroundZoneTests
{
    [KilnTest]
    public void Balm_stays_with_its_original_grove_for_every_healing_tick()
    {
        var signature = SupportSpells.Signatures.Single(s => s.Spell == "healing-grove");
        Assert.Null(signature.Ability, "no second zone on a later cursor");
        Assert.Equal(SupportSpells.BalmCode, signature.Code);
        var grove = Assert.NotNull(Blocks.Find(signature.Spell, "more-spells") as SpellHandle);
        var zone = Assert.NotNull(grove.Block.Delivery as ZoneBlock);
        Assert.True(zone.Affects == AreaAffects.Friends && zone.Effects.All(e => e.Inline?.Cleanses == null));
        var balm = Assert.NotNull(grove.Block.Eternal?.OnHit?.Single().Inline);
        Assert.True(balm.Run != null && balm.Cleanses?.Contains(BuffTag.Bleed) == true);

        const uint id = 0x7ff72001;
        var caster = new EntityId(0x7ff72002);
        Assert.Equal(12d, zone.Seconds);
        Assert.Equal(1d, zone.TickEvery);
        Assert.True(SupportSpells.RememberBalm(id, caster, signature.Code, 1_000));
        for (var t = 0; t < zone.Seconds; t++)
            Assert.True(GreaterEvocation.ZoneHas(id, caster, 1_000 + (long)(t * 1000)), $"Balm at {t} s");
        Assert.False(SupportSpells.RememberBalm(id, caster, 0, 20_000));
        Assert.False(GreaterEvocation.ZoneHas(id, caster, 20_000), "locked perk on recast");
        Assert.False(SupportSpells.RememberBalm(id, caster, 8, 21_000), "a different signature");
    }

    [KilnTest]
    public void Ground_cursors_match_the_zone_on_both_items()
    {
        foreach (var name in new[] { "healing-grove", "ice-storm", "faerie-fire", "shatter", "web", "spike-growth",
            "stinking-cloud", "slow", "void-hunger", "moonbeam", "call-lightning", "earthquake", "flaming-sphere" })
        {
            var spell = Assert.NotNull(Blocks.Find(name, "more-spells") as SpellHandle, name);
            var zone = Assert.NotNull(spell.Block.Delivery as ZoneBlock, name);
            Assert.True(spell.Block.Cast.Aim == CastAim.Ground && zone.At == PlaceAt.Aim && zone.Ahead == 0, name);
            Assert.True(zone.OnFail is { Count: 0 }, $"{name} must skip the cast when there is no aim");
            // An older host shares the same JSON. On supporting hosts verify the opt-in
            // reached the compiled model, with the mobile sphere deliberately excluded.
            if (typeof(ZoneBlock).GetProperty("GroundAim") is { } option)
                Assert.Equal(name != "flaming-sphere", option.GetValue(zone) is true, name);
            using var doc = JsonDocument.Parse(Assert.NotNull(Blocks.Lowered(name, "more-spells"), name));
            var data = doc.RootElement;
            foreach (var (index, rules) in new[] { (0, "itemRules"), (1, "eternalItemRules") })
            {
                var item = data.GetProperty("items")[index];
                var fields = item.GetProperty("fields");
                Assert.Equal("Staff_Area", fields.GetProperty("equipment.crosshairType").GetString(), name);
                Assert.Equal(zone.AimRange, fields.GetProperty("equipment.maxDistance").GetSingle(), name);
                Assert.Equal(zone.Radius, data.GetProperty(rules).GetProperty("impactValues.0x5258131e").GetSingle(), name);
            }
        }
    }
}
