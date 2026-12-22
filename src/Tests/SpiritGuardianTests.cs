// SPDX-License-Identifier: MIT
using Kiln;
using Kiln.Testing;
using Assert = Kiln.Testing.Assert;

namespace MoreSpells;

public sealed class SpiritGuardianTests
{
    [KilnTest]
    public void Three_distinct_spirits_circle_within_the_protected_radius()
    {
        var halo = Assert.NotNull(Blocks.Find("spirit-halo", "more-spells") as BlockHandle<VfxBlock>);
        var heads = halo.Block.Particles!.Where(p => p.Texture?.File == "vfx/sparkle.png")
            .Select(p => p.Shader?.Constants).Where(c => c is [2, _, _, _, _, 0, _, _]).ToArray();
        Assert.Equal(3, heads.Length);
        for (int i = 0; i < heads.Length; ++i)
        {
            var head = heads[i]!;
            Assert.InRange(head[1], 4, 5);   // inside the 6.5 m circle (0.3.0; 3-4 m in the old 5 m one)
            Assert.InRange(Math.Abs(head[4] - i * Math.Tau / 3), 0, 0.001);
            Assert.InRange(Math.Abs(head[3] * 11.8 - 5 * Math.Tau / 3), 0, 0.001);
        }
    }

    [KilnTest]
    public void Guardians_and_Grace_use_one_mobile_pulse_each()
    {
        foreach (var (status, target, look) in new[]
        {
            ("aura", AreaAffects.Enemies, "spirit-verdict"),
            ("grace-aura", AreaAffects.Friends, "spirit-mercy")
        })
        {
            var buff = Assert.NotNull((Blocks.Find("spirit-guardians-" + status, "more-spells") as BlockHandle<StatusBlock>)?.Block);
            Assert.True(buff.Refreshes && buff.Seconds == 30 && buff.TickEvery == 1);
            var pulse = Assert.NotNull(buff.OnTick?.First().Inline?.Area);
            Assert.True(pulse.Radius == 6.5f && pulse.Affects == target, $"{status}: 6.5 m");
            Assert.Equal(look, pulse.Effects.Single().Inline?.Vfx?.Name ?? "");
        }
        foreach (var name in new[] { "spirit-arrival", "spirit-halo", "spirit-verdict", "spirit-fetter", "spirit-mercy" })
            Assert.NotNull(Blocks.Find(name, "more-spells"), name);
    }

    /// <summary>0.3.0: the aura's second pulse wards your side in the same circle, you included: 10% less damage for 2 s, renewed each second.
    /// A ward and not a heal, so the Eternal's Grace stays the healing one.</summary>
    [KilnTest]
    public void Guardians_ward_your_side_in_the_same_circle()
    {
        var aura = Assert.NotNull((Blocks.Find("spirit-guardians-aura", "more-spells") as BlockHandle<StatusBlock>)?.Block);
        Assert.Equal(2, aura.OnTick?.Count ?? 0, "a pulse for the foes and one for your side");
        var friends = Assert.NotNull(aura.OnTick![1].Inline?.Area, "the second pulse is an area");
        Assert.True(friends.Radius == 6.5f && friends.Affects == AreaAffects.Friends, "your side, 6.5 m");
        var ward = Assert.NotNull((Blocks.Find("spirit-guardians-ward", "more-spells") as BlockHandle<StatusBlock>)?.Block, "the ward");
        Assert.NotNull(friends.Effects.Single().Inline?.Applies, "the pulse applies the ward");
        Assert.InRange(ward.Seconds, 1.999, 2.001, "2 s, renewed by every pulse");
        foreach (var stat in new[] { Stat.ResistPhysical, Stat.ResistMagical, Stat.ResistPoison })
            Assert.InRange(ward.Modifies[stat], 0.0999, 0.1001, $"{stat}: 10% less");
        Assert.True(ward.OnTick is null or { Count: 0 }, "the ward heals nothing: healing is Grace's");
    }

    [KilnTest(TimeoutSeconds = 40)]
    public async Task Guardians_hurt_and_hinder_an_enemy_but_spare_their_holder(TestContext t)
    {
        var ward = Assert.NotNull(Blocks.Find("spirit-guardians-aura", "more-spells"));
        var slow = Assert.NotNull(Blocks.Find("spirit-guardians-slow", "more-spells"));
        // This plateau is near the lab bot. Far outside the loaded region an actor can fall for
        // several seconds and take unrelated damage just as the Hindered status expires.
        var place = new WorldPosition(3718.8, 843.2, 1445.3);
        var opts = new SpawnOptions { Tag = "more-spells-test", Flags = SpawnFlags.Transient };
        var holder = await Spawn.Entity("Enemy_Scavenger_Melee03", place, 0, opts);
        EntityId target = default;
        try
        {
            target = await Spawn.Entity("Enemy_Scavenger_Melee03", place with { X = place.X + 2 }, 0, opts);
            await t.Ticks(5);
            var caster = Creatures.Of(holder);
            var enemy = Creatures.Of(target);
            caster.AiEnabled = false;
            enemy.AiEnabled = false;
            caster.Faction = Faction.PlayerAlly;
            await t.Ticks(3);
            var before = Assert.NotNull(enemy.Inspect()).Health;
            var own = Assert.NotNull(caster.Inspect()).Health;
            await Abilities.RunImpact("more-spells.spirit-guardians.delivery", place,
                new ImpactOptions { Root = holder, Tag = "more-spells-test" });
            await t.Until(() => Abilities.BuffsOf(target).Any(b => b.Id == slow.Id), TimeSpan.FromSeconds(5),
                "first spirit pulse places Hindered on a nearby enemy");
            await t.Ticks(4);
            var looks = new CharacterEffects.Bindings();
            Assert.True(looks.VisibleOn(holder).Any(l => l.Today == "spirit-halo"), "the cast starts the orbit");
            var first = Assert.NotNull(enemy.Inspect()).Health;
            Assert.True(first < before, "the pulse reduced enemy health");
            Assert.Equal(own, Assert.NotNull(caster.Inspect()).Health);
            await Abilities.RunImpact("more-spells.spirit-guardians.delivery", place,
                new ImpactOptions { Root = holder, Tag = "more-spells-test" });
            await t.Ticks(4);
            Assert.Equal(1, Abilities.BuffsOf(holder).Count(b => b.Id == ward.Id));
            Assert.Equal(first, Assert.NotNull(enemy.Inspect()).Health, "a recast does not give a free damage pulse");
            await t.Until(() => enemy.Inspect()?.Health < first, TimeSpan.FromSeconds(5), "the next pulse hurts the same enemy");
            Assert.True((await Abilities.RemoveBuff(holder, ward.Guid)).Ok, "the aura can be dispelled");
            var after = Assert.NotNull(enemy.Inspect()).Health;
            await t.Until(() => !Abilities.BuffsOf(target).Any(b => b.Id == slow.Id), TimeSpan.FromSeconds(5),
                "the slow wears off after dispelling the aura");
            Assert.True(!looks.VisibleOn(holder).Any(), "the orbit stops with the aura");
            Assert.True(Assert.NotNull(enemy.Inspect()).Health >= after, "the spirits stopped dealing damage");
        }
        finally
        {
            if (!target.IsNone) Spawn.Destroy(target);
            Spawn.Destroy(holder);
        }
    }
}
