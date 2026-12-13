# Mana and damage in 0.2.1-preview.1

This pass covers the 66 progression spells and their 66 Eternal versions. It keeps the recipes, drops, item levels, cast times and signature unlocks of 0.2.0. Orbital Strike remains a free Creative experiment outside progression.

## Vanilla reference points

The [1.0 spell tables](https://allthings.how/enshrouded-1-0-how-to-get-every-spell/) list base card power, mana and charge time. The [Enshrouded Wiki](https://enshrouded.wiki.gg/wiki/Spells) and [item catalog](https://metabot.gg/en/enshrouded/items/ammunition) cover Eternal variants. The samples span early bolts, long casts, fields and held channels. These values describe the spell items before staff bonuses or enemy defenses.

| Vanilla staff spell | Level | Power | Mana | Charge time |
|---|---:|---:|---:|---:|
| Fire Bolt II | 5 | 23 | 29 | 0.75 s |
| Ice Bolt I | 5 | 31 | 47 | 1 s |
| Eternal Ice Bolt I | 5 | 31 | 52 | 1 s |
| Chain Lightning I | 12 | 64 | 65 | 1.2 s |
| Fireball II | 15 | 120 | 67 | 2.5 s |
| Eternal Fireball I | 15 | 120 | 95 | 2.5 s |
| Bonestorm I | 15 | 20 | 19 | 0.5 s |
| Blizzard II | 22 | 12 | 134 | 2 s |
| Shroud Meteor | 27 | 197 | 182 | 4 s |
| Shroud Beam | 30 | 59 | 42 | 2 s |
| Fireball III | 30 | 207 | 157 | 2.5 s |
| Eternal Shroud Beam | 45 | 82 | 62 | 2 s |
| Eternal Shroud Meteor | 45 | 304 | 389 | 4 s |
| Ice Bolt IV | 47 | 147 | 186 | 1 s |
| Chain Lightning II | 47 | 200 | 200 | 1.2 s |
| Fireball IV | 47 | 302 | 210 | 2.5 s |

[Keen’s combat notes](https://enshrouded.com/en-us/news/10-combat-changes-and-additions) tie mana and charge time to damage and usability. [Patch 1.0.2.0](https://enshrouded.com/en-us/news/changelog-for-patch-2) lowered Blizzard’s tick frequency and removed Pillar of Flames’ ability to keep small foes stunned. This pass prices control alongside output and considers both short exposure and full duration.

For utility, compare Entangle at 13, 22 and 39 mana with the Eternal at 58. Chain Heal costs 38 and 58. Protective Barrier costs 260 at level 38 and protects a much larger pool than False Life. A straight comparison of healing card power to a flat heal would overstate the difference. See the [support and utility tables](https://allthings.how/enshrouded-1-0-how-to-get-every-spell/).

## How to read the numbers

- Pairs show **charge / Eternal**. A single number applies to both. Mana and primary power show **0.2.0 → preview** when changed. Prices precede equipment bonuses and perk discounts.
- Power is the base of one hit, ray, opening burst or pulse. A dash means the item has no primary hit. Check the notes for summoned, delayed, healing or retaliation effects. All 33 Eternals without a primary hit now clear the Fireball power inherited from the starter item.
- Full-contact totals assume the target stays inside the effect for its whole duration. Real HP loss depends on the staff, attributes, hit type, criticals, resistances, overlap and enemy movement. Repeated flat effects skip the staff’s added item power. They still use combat modifiers. In Kiln 32.38 a burst and first pulse from one program on the same target in one step compete, so Ice Storm and Earthquake count the stronger opening impact only.
- A [base pool of 100 mana grows by 20 per Spirit](https://metabot.gg/en/enshrouded/mechanics). Zero, five, ten and fifteen Spirit give useful 100, 200, 300 and 400 mana comparisons before gear. At 100, Thorn Lash falls from 12 casts to two. At 200, a charge of Ice Storm leaves enough for a charge of Thunderwave. A 300 pool can fund a charge of Meteor Swarm, but its Eternal version calls for a larger pool or cost reductions.
- Held spells pay repeatedly. Magic Missile pays four times per nominal firing second, giving 48 / 104 mana per second for 44 / 64 base power before equipment, or 128 with Twin Darts if both connect. The three beam copies pay twice per loop second and can hit four times. Fire Breath and Ice Beam each spend 84 / 124 mana per second and Drain Life spends 72 / 104. Wind-up, missed hits and regeneration affect practical uptime.

## Bolts, bursts and volleys

| Spell | Level | Mana | Power | What the cast buys |
|---|---:|---:|---:|---|
| Ray of Frost | 6 | 36 → 40/48 | 30/45 → 30/36 | A cheaper Ice Bolt alternative with chill. Brittle rewards a follow-up. |
| Chill Touch | 8 | 34 → 36/42 | 32/48 → 32/38 | Withered counters healing but supplies no slow. |
| Thorn Lash | 8/18 | 8/6 → 38/44 | 34 | 34 pierce plus pull. The base pool covers two casts, like Ice Bolt I. |
| Magic Missile | 7/22 | 13/17 → 12/26 | 10/15 → 11/16 | Per payment. Homing helps accuracy. The signature doubles the volley to 32. |
| Thunderclap | 12 | 58 → 48/58 | 45/68 → 45/54 | Short 3 m shove. Static Charge can return 25 once per second. |
| Burning Hands | 13 | 62 → 54/64 | 52/78 → 52/62 | Short cone plus five seconds of burning. |
| Thunderwave | 14 | 78 → 65/76 | 52/78 → 56/66 | Pay more than Thunderclap for a 5 m push and stronger flinch. |
| Frost Shard | 12 | 66 → 58/70 | 48/72 → 48/57 | A small splash and chill trade single-target power for coverage. |
| Eldritch Blast | 13/28 | 70/90 → 52/115 | 44/66 → 48/64 | Knockback bolt. At full enhancement two bolts offer up to 128. |
| Scorching Ray | 16/31 | 85/110 → 80/145 | 26/39 → 26/32 | Three rays give 78 or 96, up to 160 with five rays. Spread limits overlap. |
| Shatter | 16 | 85 → 80/94 | 85/128 → 80/94 | A fast targeted stagger with a smaller burst than Fireball II. |
| Heat Metal | 16 | 72 → 68/80 | 25/38 → 25/30 | Add up to ten ticks of 8 with a chance to disarm. |
| Lightning Bolt | 22 | 105 → 108/128 | 95/143 → 95/112 | Piercing can pay out across a line. The fork increases group damage. |
| Cone of Cold | 29 | 150 → 140/164 | 115/173 → 110/130 | Pay for freeze and a wide cone. Shatter can add a nearby 70. |
| Prismatic Spray | 37 | 190 → 185/215 | 170/255 → 160/188 | A close cone with variable damage type and status. A second colour adds upside. |
| Disintegrate | 38 | 215 → 195/235 | 260/390 → 190/225 | Fast single hit below a charged Fireball. A killing blow can refund 108. |
| Sunburst | 46 | 280 → 245/285 | 140/210 → 145/170 | Wide burst with a two-second stun. Costs more than a single-target hit. |
| Circle of Death | 47 | 290 → 260/305 | 170/255 → 175/205 | 18 m reach. Last Breath can chain extra bursts of 35 from kills. |

## Native beams and meteors

| Spell | Level | Mana | Power | What the cast buys |
|---|---:|---:|---:|---|
| Fire Breath | 30/45 | 42/62 | 54/81 | 54 / 81 per contact. Burning offsets slightly lower power than Shroud Beam. |
| Ice Beam | 30/45 | 42/62 | 52/78 | 52 / 78 per contact. Slow and eventual freeze trade power for control. |
| Drain Life | 24/38 | 36/52 | 42/63 | 42 / 63 per contact. Lower power pays for life steal. Soul Harvest refunds 30 per kill. |
| Meteor | 27/45 | 182/389 | 190/285 | 190 / 285 on the native meteor schedule. Burning and Aftershock add value. |
| Meteor Swarm | 46/50 | 300/390 | — | 95 / 140 per impact plus burn. Four impacts, five with the signature. Coverage over single-target damage. |

## Persistent damage and summons

| Spell | Level | Mana | Power | What the cast buys |
|---|---:|---:|---:|---|
| Moonbeam | 16/31 | 95/120 → 86/138 | 20/30 | Ten ticks give 200 / 300 if you keep the target inside a 2.5 m radius. |
| Flaming Sphere | 17/32 | 100/130 → 96/162 | 4/6 | Up to 60 contacts give 240 / 360 plus burning. The moving orb made 46 contacts on a stationary enemy in the server test. |
| Call Lightning | 29/44 | 160/205 → 175/245 | 60/90 → 40/60 | One selection pass then up to nine strikes for 360 / 540. The fork drops from 60 to 30 on a second foe. |
| Wall of Fire | 30/45 | 150/195 → 155/220 | 18/27 | One crossing can burn. Holding a target there for 15 ticks deals 270 / 405 before the burn. |
| Ice Storm | 24 | 125 → 135/160 | 60/90 → 60/72 | Hail drops from 25 to 18 per pulse. The burst and seven later hits total 186 / 198. |
| Spike Growth | 17/27 | 24/19 → 65/76 | 12 | Twelve ticks of 12 pierce give 144 plus a slow. Strong at a choke point. |
| Stinking Cloud | 22/32 | 34/27 → 82/96 | 14 | Ten ticks of 14 poison give 140. Larger area and repeated flinch justify the premium. |
| Cloudkill | 29/45 | 150/120 → 150/180 | 16 | Fifteen ticks of 16 poison give 240. The cloud rolled past a stationary foe after 10 hits in the server test. |
| Void Hunger | 30 | 155 → 155/195 | 24 | Ten ticks of 10 ice and 14 shroud give 240. The twin boosts both schools and can refund 40 after a kill. |
| Earthquake | 46/50 | 300/240 → 270/320 | 90/135 | Opening 90 / 135 plus four later shocks of 15 gives 150 / 195. The stagger reaches 15 m. The crater has a 2 m radius. |
| Blade Barrier | 37/47 | 150/120 → 150/180 | 12 | Up to 30 contacts of 12 cut give 360. Foes can stand inside or outside the ring. |
| Spirit Guardians | 29/30 | 80/64 → 145/180 | — | Pulses drop from 15 to 10, up to 300 over 30 s plus slow. The server test recorded 28 hits. Grace can heal allies for 8 each pulse. |
| Spiritual Weapon | 24/34 | 36/29 → 75/90 | — | One native shock totem with a 30 s cap. Its targeting and lifetime determine output. |
| Conjure Animals | 28/45 | 100/80 → 115/135 | — | Two wolves for up to a minute. Retargeting, travel and survival determine damage. |

## Control and marked attacks

| Spell | Level | Mana | Power | What the cast buys |
|---|---:|---:|---:|---|
| Web | 16/26 | 22/18 → 32/38 | — | A 12 s slowing field costs more than a similar early single-target snare. |
| Faerie Fire | 14 | 70 → 56/66 | — | Twenty seconds of party damage amplification on a chosen patch. |
| Gust of Wind | 15/25 | 20/16 → 16/20 | — | Affordable push with no direct hit. |
| Hold Person | 25/34 | 32/26 → 38/46 | — | Four seconds of single-target stun, root against players. |
| Slow | 21/31 | 28/22 → 40/48 | — | Three seconds of area coverage can slow a crowd for 15 s. |
| Hunter’s Mark | 14/15 | 25/20 → 30/35 | — | Single-target 20% vulnerability. A marked kill returns 10. |
| Searing Strike | 16/17 | 30/24 → 42/50 | — | A follow-up attack adds 30 fire and six ticks of 8. Requires another hit. |
| Thunder Strike | 17 | 30/24 → 36/44 | — | A follow-up attack adds 45 shock and knockback. Arc adds 25 nearby. |

## Healing and protection

| Spell | Level | Mana | Power | What the cast buys |
|---|---:|---:|---:|---|
| Healing Word | 13/15 | 30/24 → 30/36 | — | 60 health for one target. A small emergency heal fits the starter pool. |
| Mass Healing Word | 29/30 | 75/60 → 68/78 | — | 90 health per ally in 15 m. Kept below the stronger close heal. |
| Mass Cure Wounds | 37/38 | 95/76 → 95/110 | — | 180 health in 10 m plus bleed removal. Purge adds two cleanses. |
| Healing Grove | 23/27 | 55/44 → 60/72 | — | Up to 144 health per ally over 12 s requires staying in the field. |
| Goodberry | 5/15 | 8/6 → 20/22 | — | Ten berries per cast. Food slots and time limit the value of stored healing. |
| Lesser Restoration | 16/17 | 35/28 → 35/50 | — | Nearby cleanse. The signature adds a short party ward. |
| Bless | 14/15 | 35/28 → 44/52 | — | A full minute of party offense and defense. Fortune adds critical chance. |
| Mage Armor | 8/10 | 20/16 → 24/38 | — | Long armor buff. Bulwark also gives a 50-point shield. |
| Elemental Ward | 13/15 | 30/24 → 30/42 | — | Six seconds of elemental protection. Siphon adds a 60-point shield and healing. |
| False Life | 13/22 | 35/28 → 20/24 | — | 30 absorption. The cheapest refillable shield. |
| Armor of Agathys | 17/29 | 45/36 → 35/42 | — | 40 absorption plus 10 ice and slow on contact while shielded. |
| Greater Invisibility | 37/38 | 90/72 → 115/135 | — | Six seconds of protection and disengagement. Ambush rewards attacking from concealment. |

## Mobility and exploration

| Spell | Level | Mana | Power | What the cast buys |
|---|---:|---:|---:|---|
| Longstrider | 6/16 | 10/8 → 12/14 | — | Long travel buff without direct combat output. |
| Feather Fall | 7/17 | 12/10 → 12/15 | — | A minute of party fall protection must remain affordable in an emergency. |
| Haste | 23/33 | 30/24 → 48/56 | — | A substantial 30 s speed boost followed by a short penalty. |
| Blink | 16/38 | 50/40 → 44/56 | — | Two short jumps from 100 mana. The 35 m twin gets range and cost perks. |
| Dimension Door | 38/46 | 110/85 → 110/130 | — | Long jump and a party portal, well above a short Blink. |
| Word of Recall | 26/36 | 40/32 → 40/45 | — | Delayed return with a fixed destination. |
| Fly | 37/44 | 60/48 → 75/88 | — | Thirty seconds of flight and a soft landing. Still fits a base pool. |
| Shape Earth | 6/16 | 10/8 → 10/12 | — | Small terrain edit for repeat building use. |
| Light | 5/15 | 3/2 → 3 | — | Keep basic visibility accessible with either version. |

## What the server measured

In one dedicated-server run on Kiln 32.38, a test caster placed fields on an invulnerable enemy about 8 m away. Both versions of Moonbeam hit ten times, Wall of Fire hit 15 times, and Call Lightning hit nine times after a successful retry on unloaded terrain. Ice Storm produced a 60-point opening event and eight 18-point hail events. The opening and first hail event overlap. Spirit Guardians struck a separate nearby foe 28 times for 280 base power in total.

These counts come from the delivery programs. Each number measures the damage sent into combat before defenses, criticals and same-step hit selection. Treat it as a way to compare spells. Final HP loss and time spent in a moving field will vary.

## Check the balance in play

Keep the staff, armor, food, target level and distance fixed. Start without cost or critical perks. Use a training dummy for repeatability and a moving enemy for time in a zone. Repeat with the unenhanced Eternal, then the fully upgraded one. Record non-critical HP loss separately from criticals, starting and ending mana, and any refund. Compare a second staff with higher power to check scaling.

1. Alternate Fire Bolt, Ice Bolt, Thorn Lash and Ray of Frost from a full 100 pool. Check the card and immediate mana debit before regeneration.
2. Compare Disintegrate with Fireball III on one enemy, then three. Check the 108 refund on a killing shot with Reclaimed. Compare Thunderclap’s refund against one target and a group.
3. Hold each channel for two seconds after wind-up. Compare Magic Missile with Bonestorm. Count payments separately from visible darts. Repeat with Twin Darts.
4. Test two seconds of contact and full exposure to each field. Check the first and later pulses separately. Walk out and back in. Try Call Lightning in the open, then under a solid roof, and unlock Forked Strike with two separated foes.
5. Cast False Life, Armor of Agathys and Mage Armor separately. Record damage absorbed and recast costs. Compare each party heal on one injured player and a group. Time the wolves and the totem against two successive enemies.
