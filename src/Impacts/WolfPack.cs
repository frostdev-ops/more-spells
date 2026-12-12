// SPDX-License-Identifier: MIT
using Kiln;

namespace MoreSpells;

/// <summary>Conjure Animals leaves movement, target selection and damage to the wolf. If it reaches a new enemy
/// but sits idle, ask its own combat AI for another bite. Only this spell's summons get the extra rule.</summary>
internal sealed class WolfPack(Logger log)
{
    internal const string Template = "Enemy_Wildbeast_wolf_earlygame";
    private const string Group = "more-spells:conjure-animals";
    // The short bite on this template's EnemyArsenalReference (2 m reach, 1 m height). Its other attack is a
    // running lunge, with a 3 m minimum. Use the bite's id so another mod adding attacks can't change the index.
    internal static readonly Guid Bite = new("1768f0a1-e567-4e0e-9e33-39fd7ec68972");
    // The attack's Enemy_Wildlife_Wolf_Attack_Bite sequence supplies both native contacts, stagger and damage.
    private static readonly Guid BiteSequence = new("5ae5109d-c3fb-43f5-8e99-9fe6e845c66d");
    private const double Reach = 2, Rest = 2;
    private ArsenalHandle? _copy;
    private bool _warned;

    internal static bool InReach(Faction faction, bool dead, double distance, double height) =>
        !dead && distance <= Reach && Math.Abs(height) <= 1 &&
        faction is not (Faction.None or Faction.Environment or Faction.Player or Faction.AutomatedPlayer
            or Faction.PlayerAlly or Faction.FarmAnimal or Faction.Wildlife);

    private static bool CanBite(NpcView wolf)
    {
        if (!Creatures.Available || !World.Available || wolf.Info is not { Dead: false, Faction: Faction.PlayerAlly } w ||
            w.Target.IsNone || w.Target.IsPlayer || Summons.OwnerOf(w.Entity).IsNone ||
            (w.DisabledFeatures & EnemyFeatures.Combat) != 0 ||
            Abilities.SequenceOf(w.Entity) is not { Sequence: 0 }) return false;
        return Creatures.Of(w.Target).Inspect() is { Kind: CreatureKind.Enemy, Health: > 0 } foe &&
            World.TryGetPosition(w.Entity, out var here) && World.TryGetPosition(w.Target, out var there) &&
            InReach(foe.Faction, foe.Dead, here.DistanceTo(there), here.Y - there.Y);
    }

    internal static ArsenalSpec FollowUp(Guid original) => new()
    {
        From = original,
        Rules =
        [
            new ArsenalRule
            {
                Name = "conjure-animals-bite", Every = 0.25, Cooldown = 3,
                // Play the bite directly. The selector can repeatedly queue it without starting the animation.
                // Recheck target, path and facing in the AI step itself, even when the
                // last tick's CanBite was true. CooldownConstrain counts time since *any* attack, including a lunge.
                If = [
                    Is.Game("StateConstrain", ("states", new[] { "Combat" })),
                    Is.Game("HasCombatTargetConstrain"),
                    Is.Game("IsPlayerTargetConstrain", ("isPlayer", true)).Not(),
                    Is.Game("IsAnyAttackSelectedConstraint").Not(),
                    Is.Game("CombatStateConstrain", ("combatStates", new[] {
                        "Attack", "AttackExecution", "Block", "Dodging", "Taunt", "CallForHelp", "CustomBehavior" })).Not(),
                    Is.Game("CooldownConstrain", ("duration", Rest)),
                    Is.TargetWithin(Reach),
                    Is.Game("AngleToTargetConstrain", ("minAngle", 0), ("maxAngle", 45)),
                    Is.Game("ClearPathConstrain", ("checkSolidColliders", true)),
                    Is.Custom(CanBite, every: 0.1)
                ],
                Do = [Act.Game("PlayActionSequenceAction", ("sequence", BiteSequence), ("waitUntilFinished", true))]
            }
        ]
    };

    // A release is on a job thread. Wait on the server tick thread for both the delivery's tracked pair and
    // the next-step installation of the private arsenal. No background loop stays with the wolves.
    internal async Task OnSummon(EntityId caster, Scheduler scheduler)
    {
        try
        {
            if (!Creatures.Available || !Arsenals.Available || Creatures.Template(Template) is not { } wolf ||
                Arsenals.Info(wolf.Arsenal) is not { } source || !source.Attacks.Any(a => a.Id == Bite && a.Sequence == BiteSequence))
            {
                Warn("the game's wolf bite or arsenal writer is unavailable");
                return;
            }
            _copy ??= Arsenals.Define("conjure-animals-pack", FollowUp(wolf.Arsenal));
            await scheduler.NextTick();
            await scheduler.NextTick();
            if (Arsenals.Info(_copy.Id) is not { IsKiln: true, Problems.Count: 0 } copy ||
                copy.Rules.Count <= source.Rules.Count)
            {
                Warn("the extra attack rule was not installed");
                return;
            }
            // At a recast boundary the previous pair may still be in the summon table. Count only new assignments.
            var assigned = 0;
            for (var attempt = 0; attempt < 90; attempt++)
            {
                assigned += Equip(caster, wolf, _copy.Id);
                if (assigned >= 2) return;
                await scheduler.NextTick();
            }
        }
        catch (Exception ex) { Warn(ex.Message); }
    }

    internal static int Equip(EntityId caster, CreatureTemplate wolf, Guid arsenal)
    {
        if (!Creatures.Available) return 0;
        var count = 0;
        foreach (var entity in Summons.Of(caster, Group))
        {
            var c = Creatures.Of(entity);
            if (c.Inspect() is not { Dead: false, Faction: Faction.PlayerAlly } info ||
                info.Template != wolf.Id || c.Arsenal != wolf.Arsenal) continue;
            c.Arsenal = arsenal;
            // The bite contacts are narrow boxes a metre in front of the wolf. The shared wild wolf
            // can stop as far away as 2.25 m. Face the target, keeping this summon within biting distance.
            c.Ai.Set("combatSetup.preferedDistanceEngaged", 1.1);
            c.Ai.Set("combatSetup.preferedDistanceEngagedVariation", 0.1);
            c.Ai.Set("combatSetup.attackMoveSettings.alwaysLookAtCombatTarget", true);
            count++;
        }
        return count;
    }

    private void Warn(string reason)
    {
        if (_warned) return;
        _warned = true;
        log.Warn($"more-spells: Conjure Animals uses the unmodified wolf AI here: {reason}");
    }
}
