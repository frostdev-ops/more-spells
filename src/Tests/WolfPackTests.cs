// SPDX-License-Identifier: MIT
using Kiln;
using Kiln.Testing;
using Assert = Kiln.Testing.Assert;

namespace MoreSpells;

public sealed class WolfPackTests
{
    [KilnTest]
    public void The_wolves_retry_only_against_living_enemies_in_reach()
    {
        // The first victim dies. A second enemy walks into range, then a third. No target is latched.
        Assert.True(!WolfPack.InReach(Faction.Scavenger, true, 1, 0));
        Assert.True(!WolfPack.InReach(Faction.Scavenger, false, 2.1, 0));
        Assert.True(WolfPack.InReach(Faction.Scavenger, false, 2, 0));
        Assert.True(WolfPack.InReach(Faction.Skeleton, false, 1.5, -1));
        Assert.True(!WolfPack.InReach(Faction.Skeleton, false, 1.5, 1.1));
        Assert.True(!WolfPack.InReach(Faction.Skeleton, false, 1.5, -1.1));
        foreach (var faction in new[] { Faction.None, Faction.Environment, Faction.Player, Faction.AutomatedPlayer,
                     Faction.PlayerAlly, Faction.FarmAnimal, Faction.Wildlife })
            Assert.True(!WolfPack.InReach(faction, false, 1, 0), $"never bite {faction}");
    }

    [KilnTest]
    public void The_bite_rule_keeps_the_games_attacks_and_waits_between_retries()
    {
        var source = new Guid("3455f88c-a026-41f3-823e-c63c7a7112a4");
        var copy = WolfPack.FollowUp(source);
        Assert.True(copy.From == source && copy.Attacks.Count == 0, "inherit the regular bite and lunge unchanged");
        var rule = copy.Rules.Single();
        Assert.True(rule.When == RuleMode.OnUpdate, "keep checking after the first enemy");
        Assert.True(rule.Every > 0 && rule.Every < rule.Cooldown && rule.Cooldown >= 3, "give regular attacks priority");
        Assert.True(copy.PickTarget == null, "only the game's chosen target");
        Assert.Equal(Act.Game("PlayActionSequenceAction", ("sequence", new Guid("5ae5109d-c3fb-43f5-8e99-9fe6e845c66d")),
            ("waitUntilFinished", true)).ToJson(), rule.Do.Single().ToJson(), "start the wolf's own short bite");
        var checks = rule.If.Select(c => c.ToJson()).ToHashSet();
        Assert.True(checks.Contains(Is.TargetWithin(2).ToJson()));
        Assert.True(checks.Contains(Is.Game("AngleToTargetConstrain", ("minAngle", 0), ("maxAngle", 45)).ToJson()));
        Assert.True(checks.Contains(Is.Game("ClearPathConstrain", ("checkSolidColliders", true)).ToJson()));
        Assert.True(checks.Contains(Is.Game("IsAnyAttackSelectedConstraint").Not().ToJson()));
        Assert.True(checks.Contains(Is.Game("CooldownConstrain", ("duration", 2)).ToJson()));
        Assert.True(checks.Any(c => c.Contains("CombatStateConstrain") && c.Contains("AttackExecution")));
    }

    [KilnTest(TimeoutSeconds = 40)]
    public async Task The_wolf_rule_installs_on_its_own_copy_of_the_games_arsenal(TestContext t)
    {
        if (!Creatures.Available || !Arsenals.Available) { Assert.Skip("no creature arsenal writer"); return; }
        var wolf = Assert.NotNull(Creatures.Template(WolfPack.Template));
        var original = Assert.NotNull(Arsenals.Info(wolf.Arsenal));
        Assert.True(original.Attacks.Any(a => a.Id == WolfPack.Bite));
        using var copy = Arsenals.Define("conjure-animals-test", WolfPack.FollowUp(wolf.Arsenal));
        await t.Ticks(2);
        var actual = Assert.NotNull(Arsenals.Info(copy.Id));
        Assert.True(copy.Id != wolf.Arsenal && actual.IsKiln && actual.Problems.Count == 0);
        Assert.True(actual.Attacks.SequenceEqual(original.Attacks));
        Assert.Equal(original.Rules.Count + 1, actual.Rules.Count);
        Assert.Equal(original.Rules.Count, Assert.NotNull(Arsenals.Info(wolf.Arsenal)).Rules.Count);

        // Use the real delivery. A fabricated tracking group would let this pass if the spell's
        // summon options changed and the release handler never found the pack.
        // Stay on the same terrain-loaded plateau as the moving aura fixture and the lab player.
        var place = new WorldPosition(3718.8, 843.2, 1445.3);
        var caster = await Spawn.Entity(WolfPack.Template, place, 0,
            new SpawnOptions { Tag = "more-spells-test", Flags = SpawnFlags.Transient });
        try
        {
            await t.Ticks(5);
            var other = Creatures.Of(caster);
            other.AiEnabled = false;
            other.Faction = Faction.PlayerAlly;
            await Abilities.RunImpact("more-spells.conjure-animals.delivery", place,
                new ImpactOptions { Root = caster, Tag = "more-spells-test" });
            await t.Until(() => Summons.Count(caster) == 2, TimeSpan.FromSeconds(4), "the spell tracks both summons");
            await t.Ticks(3);
            Assert.Equal(2, WolfPack.Equip(caster, wolf, copy.Id), "both allied summons get the rule");
            await t.Ticks(2);
            Assert.True(other.Arsenal == wolf.Arsenal, "an unrelated wolf is unchanged");
            const string distance = "combatSetup.preferedDistanceEngaged";
            var originalDistance = other.Ai.Get(distance);
            foreach (var id in Summons.Of(caster))
            {
                var ally = Creatures.Of(id);
                Assert.True(ally.Arsenal == copy.Id, "uses the private arsenal");
                var actualDistance = ally.Ai.Get(distance, out var privateCopy);
                Assert.True(privateCopy && actualDistance != originalDistance, "only the pack closes to bite range");
            }
            Assert.Equal(0, WolfPack.Equip(caster, wolf, copy.Id), "no duplicate assignments");
        }
        finally
        {
            Summons.Despawn(caster);
            Spawn.Destroy(caster);
        }
    }
}
