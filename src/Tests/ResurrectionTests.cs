// SPDX-License-Identifier: MIT
// Tests of the 0.3.0 support spells, Resurrection and Warding Circle. The first four run the C# directly and also run offline
// (tests/Program.cs): whom a Resurrection raises, what its caster is told when it raises nobody, and that Hallowed Ground stays with the circle
// it was cast with. The last two read back the blocks in a running game (`kiln test more-spells`). A real revive needs two players and one of
// them downed: that is a lab's (docs/PLAYTEST.md, 0.3.0 checks).
using Kiln;
using Kiln.Testing;
using Assert = Kiln.Testing.Assert;

namespace MoreSpells;

public sealed class ResurrectionTests
{
    private const string Mod = "more-spells";
    private static readonly EntityId A = new(0x7ff73001), B = new(0x7ff73002), C = new(0x7ff73003);

    [KilnTest]
    public void Resurrection_raises_only_the_nearest_downed_ally_within_thirty_metres()
    {
        Assert.Equal(0, Resurrection.Pick([], false).Count, "nobody downed: nobody raised");
        Assert.True(Resurrection.Pick([(A, 12), (B, 4.5), (C, 29)], false).SequenceEqual([B]), "the nearest, and only one");
        Assert.True(Resurrection.Pick([(A, 30)], false).SequenceEqual([A]), "30 m is still in reach");
        Assert.Equal(0, Resurrection.Pick([(A, 30.01), (B, 45)], false).Count, "past 30 m is out of reach");
        Assert.True(Resurrection.Pick([(A, double.NaN), (EntityId.None, 1), (B, 20)], false).SequenceEqual([B]),
            "a distance that could not be read, or no player, is never picked");
        Assert.InRange(Resurrection.Distance(new WorldPosition(0, 0, 0), new WorldPosition(3, 4, 12)), 12.999, 13.001,
            "the reach is measured straight, height included");
    }

    [KilnTest]
    public void Mass_Revival_raises_every_downed_ally_in_reach_nearest_first_at_most_eight()
    {
        Assert.True(Resurrection.Pick([(A, 12), (B, 4.5), (C, 31)], true).SequenceEqual([B, A]),
            "all in reach, nearest first; the one past 30 m stays down");
        var crowd = Enumerable.Range(1, 12).Select(i => (Player: new EntityId(0x7ff73100u + (uint)i), Distance: 30.0 - i)).ToList();
        var raised = Resurrection.Pick(crowd, true);
        Assert.Equal(Resurrection.MassMost, raised.Count, "at most eight at once");
        Assert.True(raised.SequenceEqual(crowd.OrderBy(c => c.Distance).Take(Resurrection.MassMost).Select(c => c.Player)), "the nearest eight");
        // the native reads the signature at the cast: only Mass Revival's own number counts
        Assert.True(SupportSpells.InForce(SupportSpells.MassRevivalCode, SupportSpells.MassRevivalCode), "Mass Revival in force");
        Assert.True(!SupportSpells.InForce(0, SupportSpells.MassRevivalCode), "no enhancement: the nearest only");
        Assert.True(!SupportSpells.InForce(SupportSpells.HallowCode, SupportSpells.MassRevivalCode), "another Eternal's number: the nearest only");
    }

    /// <summary>Like Fly and Word of Recall (0.2.3), a Resurrection that raises nobody says why in chat, and only the ammo version's charge
    /// comes back: an Eternal has none to give.</summary>
    [KilnTest]
    public void With_nobody_to_raise_the_caster_is_told_why_and_only_an_ammo_cast_is_told_its_charge_came_back()
    {
        Assert.Equal("Resurrection • No downed ally within 30 m to raise. Your charge came back.",
            ControlSpells.RefusalText(Texts.En, ControlSpells.Raise, Resurrection.Name, Resurrection.NoneInReachText, refunded: true), "an ammo cast");
        Assert.Equal("Resurrection • No downed ally within 30 m to raise.",
            ControlSpells.RefusalText(Texts.En, ControlSpells.Raise, Resurrection.Name, Resurrection.NoneInReachText, refunded: false), "an Eternal's cast");
        // 0.3.0: in the caster's language; each names the code's reach
        Assert.Equal("Résurrection • Aucun allié à terre à moins de 30 m à relever. Votre charge vous est rendue.",
            ControlSpells.RefusalText(Texts.Fr, ControlSpells.Raise, Resurrection.Name, Resurrection.NoneInReachText, refunded: true), "in French");
        Assert.Equal("Auferstehung • Kein niedergestreckter Verbündeter im Umkreis von 30 m, den du wiederbeleben könntest.",
            ControlSpells.RefusalText(Texts.De, ControlSpells.Raise, Resurrection.Name, Resurrection.NoneInReachText, refunded: false), "in German");
        foreach (var language in new[] { Texts.En, Texts.Fr, Texts.De })
            Assert.True(Texts.Get(language, Resurrection.NoneInReachText).Contains($"{Resurrection.Reach:0} m", StringComparison.Ordinal),
                $"the {language} text names the code's reach");
        Assert.True(ControlSpells.Raise == "resurrection", "the cast note is kept under the spell's block name");
    }

    /// <summary>Hallowed Ground is read once, when the Eternal's circle is cast, and holds for every pulse of that circle (16 s, one every 2 s):
    /// swapping spells after the cast can't add or take it away. A recast without the enhancement, or another Eternal's number, cleanses nothing.</summary>
    [KilnTest]
    public void Hallowed_Ground_stays_with_its_circle_for_every_pulse()
    {
        const uint circle = 0x7ff73201;
        var caster = new EntityId(0x7ff73202);
        Assert.True(SupportSpells.RememberHallow(circle, caster, SupportSpells.HallowCode, 1_000), "cast with Hallowed Ground");
        for (var t = 0; t <= 16; t += 2)
            Assert.True(GreaterEvocation.ZoneHas(circle, caster, 1_000 + t * 1000L), $"Hallowed Ground at the pulse of {t} s");
        Assert.True(!GreaterEvocation.ZoneHas(circle, new EntityId(0x7ff73203), 2_000), "another caster's circle has none");
        Assert.True(!SupportSpells.RememberHallow(circle, caster, 0, 30_000), "a recast without the enhancement");
        Assert.True(!GreaterEvocation.ZoneHas(circle, caster, 30_000), "cleanses nothing");
        Assert.True(!SupportSpells.RememberHallow(circle, caster, SupportSpells.BalmCode, 31_000), "Balm's number is not Hallowed Ground's");
    }

    private static T Model<T>(string name) where T : class, IBlock =>
        Assert.NotNull((Blocks.Find(name, Mod) as BlockHandle<T>)?.Block, $"{name}: the {typeof(T).Name}");

    /// <summary>Warding Circle is a shield renewed, not a wall: every pulse starts a full shield on each ally inside, it lasts from one pulse to
    /// the next and runs out soon after its holder leaves, and Hallowed Ground's memory outlasts the circle.</summary>
    [KilnTest]
    public void Warding_Circle_renews_a_full_shield_on_each_ally_inside_at_every_pulse()
    {
        var spell = Model<SpellBlock>("warding-circle");
        var zone = Assert.NotNull(spell.Delivery as ZoneBlock, "Warding Circle is a zone");
        Assert.Equal(AreaAffects.Friends, zone.Affects, "it reaches your side");
        Assert.True(spell.Cast.Aim == CastAim.Ground && zone.At == PlaceAt.Aim, "on the ground where you aim");
        var ward = Model<StatusBlock>("warding-circle-ward");
        Assert.True(!ward.Refreshes, "each pulse ends the last shield and starts a full one");
        Assert.True(ward.Seconds > zone.TickEvery, "the shield lasts until the next pulse");
        Assert.True(ward.Seconds < 2 * zone.TickEvery, "and goes soon after its holder leaves the circle");
        Assert.True(Assert.NotNull(ward.Absorbs, "a shield").Amount > 0, "it soaks damage");
        Assert.True(zone.Seconds * 1000 < GreaterEvocation.ZoneLifeMs, "the zone memory outlasts the circle, so its last pulse still cleanses");
        var twin = Assert.NotNull(spell.Eternal, "its Eternal");
        Assert.True(twin.OnCast?.Single().Inline?.Run is { } cast && (cast.FullName ?? cast.Name).EndsWith("WardCircleCast", StringComparison.Ordinal),
            "the Eternal reads Hallowed Ground when it is cast");
        var hallow = Assert.NotNull(twin.OnHit?.Single().Inline, "Hallowed Ground on the circle's pulses");
        Assert.True(hallow.Run != null, "only on a circle cast with it");
        foreach (var tag in new[] { BuffTag.Fire, BuffTag.Poison, BuffTag.Frost })
            Assert.True(hallow.Cleanses?.Contains(tag) == true, $"it cleanses {tag.Name}");
    }

    /// <summary>Resurrection's own effect is the native (the revive is its code's, after the cast note and the reach), and Second Wind halves
    /// the damage the raised ally takes for a moment.</summary>
    [KilnTest]
    public void Resurrection_is_its_native_and_Second_Wind_halves_the_damage_taken()
    {
        var spell = Model<SpellBlock>("resurrection");
        var self = Assert.NotNull(spell.Delivery as SelfBlock, "Resurrection is cast on the caster");
        var effect = Assert.NotNull(self.Effects.Single().Inline, "one effect");
        Assert.True(effect.Run is { } run && (run.FullName ?? run.Name).EndsWith("Resurrect", StringComparison.Ordinal), "it runs Resurrect");
        Assert.True(effect.Revives is null && effect.Heal is null, "the code revives: no blocks revive or heal stands anyone up first");
        var wind = Model<StatusBlock>(Resurrection.SecondWind);
        foreach (var stat in new[] { Stat.ResistPhysical, Stat.ResistMagical, Stat.ResistPoison })
            Assert.InRange(wind.Modifies[stat], 0.4999, 0.5001, $"{stat}: half the damage");
        Assert.True(wind.Seconds is > 0 and <= 10, "for a moment, not the fight");
        Assert.True(SupportSpells.Signatures.Single(s => s.Spell == "resurrection").Ability is null, "Mass Revival is read in the cast, no ability");
    }
}
